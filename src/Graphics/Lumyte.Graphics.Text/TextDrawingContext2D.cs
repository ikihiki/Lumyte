using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Graphics.Text;

/// <summary>Owns MTSDF textures and emits only ordinary immutable 2D packet references.</summary>
/// <remarks>Use sequentially on the drawing owner thread. Dispose scene and renderer consumers before the context.</remarks>
public sealed class TextDrawingContext2D : IAsyncDisposable
{
    private readonly IGraphicDevice _device;
    private readonly TextDrawingOptions2D _options;
    private readonly DrawingPacketStore2D _packets = new();
    private readonly Dictionary<MtsdfCacheKey2D, Asset> _assets = [];
    private readonly Dictionary<PacketKey, DrawingPacketId2D> _ids = [];
    private readonly Dictionary<(GlyphRun2D Run, GlyphRunStyle2D Style, float Scale), Recording> _recordings = [];
    private readonly List<Page> _pages = [];
    private readonly Queue<Asset> _generationQueue = new();
    private int _activeGenerations;
    private long _cpuBytes;
    private long _gpuBytes;
    private long _generated;
    private long _hits;
    private long _fallbacks;
    private long _uploaded;
    private long _builds;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="TextDrawingContext2D"/> class.</summary>
    /// <param name="device">The device used by consuming 2D sessions.</param>
    /// <param name="options">Positive image and concurrency limits.</param>
    public TextDrawingContext2D(IGraphicDevice device, TextDrawingOptions2D? options = null)
    {
        ArgumentNullException.ThrowIfNull(device);
        _device = device;
        _options = options ?? new();
        ArgumentOutOfRangeException.ThrowIfLessThan(_options.UnicodeBlockSize, 16);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(_options.UnicodeBlockSize, 256);
        if ((_options.UnicodeBlockSize & (_options.UnicodeBlockSize - 1)) != 0)
        {
            throw new ArgumentException("Unicode block sizes must be powers of two.", nameof(options));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(_options.MaxCellSize, 16);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(_options.MaxCellSize, 256);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(_options.MaxCpuBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(_options.MaxGpuBytes);
        ArgumentOutOfRangeException.ThrowIfLessThan(_options.MaxConcurrentGenerations, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(_options.MaxConcurrentGenerations, 16);
        ArgumentOutOfRangeException.ThrowIfLessThan(_options.MaxUploadBytesPerFrame, 4);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(_options.MaxRecordings);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(_options.PacketCacheThreshold);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(_options.MaxUnicodeBlocks);
    }

    /// <summary>Gets the publication revision of ready distance-field bindings.</summary>
    public ulong Revision { get; private set; }

    /// <summary>Gets preparation statistics; no glyph information is sent to the 2D renderer.</summary>
    public TextDrawingStatistics2D Statistics => new()
    {
        Generations = _generated,
        CacheHits = _hits,
        Fallbacks = _fallbacks,
        UploadedBytes = _uploaded,
        PendingBlocks = _assets.Values.Count(asset => !asset.Failed && !asset.Ready),
        ResidentGlyphs = _assets.Values.Where(asset => asset.Ready).Sum(asset => asset.Image!.Cells.Count(cell => cell is not null)),
        Pages = _pages.Count,
        CpuBytes = _cpuBytes,
        GpuBytes = _gpuBytes,
        RunBuilds = _builds,
    };

    /// <summary>Polls completed CPU jobs and transfers bounded ready regions; never waits for unfinished CPU generation.</summary>
    /// <param name="cancellationToken">Cancels before admitting a transfer.</param>
    /// <returns>Completion after admitted GPU transfers are safe to publish.</returns>
    public async ValueTask AdvanceAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        foreach (Asset asset in _assets.Values.Where(asset => asset.Job is { IsCompleted: true }).ToArray())
        {
            try
            {
                asset.Image = await asset.Job!.ConfigureAwait(false);
                _generated++;
            }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or InvalidOperationException)
            {
                asset.Failed = true;
            }

            asset.Job = null;
            _activeGenerations--;
            _cpuBytes -= asset.Bytes;
            asset.Bytes = asset.Image?.Pixels.Length ?? 256;
            _cpuBytes += asset.Bytes;
        }

        StartQueued();
        int remaining = _options.MaxUploadBytesPerFrame;
        foreach (Asset asset in _assets.Values.Where(asset => asset.Image is not null && !asset.Ready && !asset.Failed).ToArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            UnicodeMtsdfBlock2D image = asset.Image!;
            if (asset.Page is null)
            {
                long bytes = image.Width * image.Height * 4L;
                if (image.Width > _device.Caps.MaxTextureDimension2D || image.Height > _device.Caps.MaxTextureDimension2D || _gpuBytes > _options.MaxGpuBytes - bytes)
                {
                    asset.Failed = true;
                    _cpuBytes -= asset.Bytes;
                    asset.Bytes = 256;
                    _cpuBytes += asset.Bytes;
                    image.ReleaseUploadPixels();
                    continue;
                }

                var page = new Page(_device, image.Width, image.Height);
                _pages.Add(page);
                _gpuBytes += bytes;
                asset.Page = page;
            }

            int x = asset.Cursor % image.Width, y = asset.Cursor / image.Width;
            int width = Math.Min(image.Width - x, remaining / 4);
            if (width == 0)
            {
                break;
            }

            int height = x == 0 && width == image.Width ? Math.Min(image.Height - y, remaining / (width * 4)) : 1;
            uint alignment = _device.GetTextureCopyLayout(TextureFormat.Rgba8Unorm).BytesPerRowAlignment;
            uint pitch = checked((((uint)width * 4) + alignment - 1) / alignment * alignment);
            using IGraphicsBuffer<byte> upload = _device.CreateBuffer<byte>(new() { Count = pitch * (uint)height, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
            await upload.MapAsync().ConfigureAwait(false);
            byte[] pixels = new byte[pitch * height];
            for (int row = 0; row < height; row++)
            {
                image.Pixels.Span.Slice((((y + row) * image.Width) + x) * 4, width * 4).CopyTo(pixels.AsSpan(checked((int)(row * pitch))));
            }

            upload.CopyFrom(pixels);
            upload.Unmap();
            Page target = asset.Page;
            using IGraphicsCommandBuffer commands = _device.CreateCommandBuffer(new());
            commands.Barrier(new BufferBarrierDesc<byte> { Buffer = upload.SliceElements(0, upload.Count), Before = new(PipelineStage.Host, ResourceAccess.HostWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
            commands.Barrier(new TextureBarrierDesc { Texture = target.Texture, Range = new(0, 1, 0, 1), BeforeState = target.Initialized ? TextureState.Sampled : TextureState.Undefined, AfterState = TextureState.CopyDestination, Before = target.Initialized ? new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead) : default, After = new(PipelineStage.Copy, ResourceAccess.CopyWrite) });
            commands.CopyBufferToTexture(new() { Buffer = upload.SliceElements(0, upload.Count), BytesPerRow = pitch, RowsPerImage = (uint)height }, new() { Texture = target.Texture, OriginX = (uint)x, OriginY = (uint)y, Width = (uint)width, Height = (uint)height });
            commands.Barrier(new TextureBarrierDesc { Texture = target.Texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.CopyDestination, AfterState = TextureState.Sampled, Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead) });
            commands.Finish();
            using IGraphicsSubmission submission = _device.Queue.Submit([commands]);
            await submission.WaitAsync().ConfigureAwait(false);
            target.Initialized = true;
            int transferred = width * height * 4;
            asset.Cursor += width * height;
            _uploaded += transferred;
            remaining -= transferred;
            asset.Ready = asset.Cursor == image.Width * image.Height;
            if (asset.Ready)
            {
                _cpuBytes -= asset.Bytes;
                asset.Bytes = 256 + (image.Cells.Count * 64L);
                _cpuBytes += asset.Bytes;
                image.ReleaseUploadPixels();
                Revision++;
            }
        }
    }

    /// <summary>Queues all eligible Unicode ranges without waiting or transferring GPU data.</summary>
    /// <param name="run">Immutable shaped text.</param>
    /// <param name="physicalScale">Positive finite physical scale.</param>
    /// <param name="style">Optional halo.</param>
    public void Prepare(GlyphRun2D run, float physicalScale = 1, GlyphRunStyle2D? style = null)
    {
        style = ValidateRequest(run, physicalScale, style);
        foreach (GlyphPlacement2D glyph in run.Glyphs)
        {
            GetAsset(glyph, run.Paint, style, physicalScale, true, out _);
        }

        StartQueued();
    }

    /// <summary>Gets complete ordinary 2D commands without scheduling generation or GPU transfers.</summary>
    /// <param name="run">Immutable shaped text.</param>
    /// <param name="drawing">Complete commands, or null while any eligible range is pending.</param>
    /// <param name="physicalScale">Positive finite physical scale.</param>
    /// <param name="style">Optional halo.</param>
    /// <returns>Whether all assets are ready or have a permanent path representation.</returns>
    public bool TryGetDrawing(GlyphRun2D run, [NotNullWhen(true)] out DrawList2D? drawing, float physicalScale = 1, GlyphRunStyle2D? style = null)
    {
        style = ValidateRequest(run, physicalScale, style);
        foreach (GlyphPlacement2D glyph in run.Glyphs)
        {
            Asset? asset = GetAsset(glyph, run.Paint, style, physicalScale, false, out int scalar);
            if (scalar >= 0 && (asset is null || (!asset.Ready && !asset.Failed)))
            {
                drawing = null;
                return false;
            }
        }

        drawing = GetDrawingCore(run, physicalScale, style, false);
        return true;
    }

    /// <summary>Queues, generates and transfers assets, then returns complete ordinary 2D commands.</summary>
    /// <remarks>Like AdvanceAsync, await this operation before another context operation. Cancellation stops this wait, not shared generation.</remarks>
    /// <param name="run">Immutable shaped text.</param>
    /// <param name="physicalScale">Positive finite physical scale.</param>
    /// <param name="style">Optional halo.</param>
    /// <param name="cancellationToken">Cancels this caller's wait.</param>
    /// <returns>The complete immutable recording.</returns>
    public async ValueTask<DrawList2D> GetDrawingAsync(GlyphRun2D run, float physicalScale = 1, GlyphRunStyle2D? style = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Prepare(run, physicalScale, style);
        DrawList2D? drawing;
        while (!TryGetDrawing(run, out drawing, physicalScale, style))
        {
            await AdvanceAsync(cancellationToken).ConfigureAwait(false);
            Task[] jobs = _assets.Values.Where(asset => asset.Job is not null).Select(asset => (Task)asset.Job!).ToArray();
            if (jobs.Length > 0)
            {
                await Task.WhenAny(jobs).WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await Task.Yield();
            }
        }

        return drawing;
    }

    /// <summary>Gets ordinary reusable packet commands for a shaped run at the requested physical scale.</summary>
    /// <param name="run">The text-owned shaped glyph snapshot.</param>
    /// <param name="physicalScale">The finite positive run-to-pixel scale.</param>
    /// <param name="style">Optional round halo.</param>
    /// <returns>The same immutable recording while resolved packet identities remain unchanged.</returns>
    public DrawList2D GetDrawing(GlyphRun2D run, float physicalScale = 1, GlyphRunStyle2D? style = null)
        => GetDrawingCore(run, physicalScale, style, true);

    /// <summary>Closes text ownership; packet leases keep referenced native atlas pages alive.</summary>
    /// <returns>Completion after outstanding CPU jobs have stopped using their snapshots.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (Asset asset in _assets.Values)
        {
            if (asset.Job is { } job)
            {
                try
                {
                    await job.ConfigureAwait(false);
                }
                catch (Exception error) when (error is ArgumentException or NotSupportedException or InvalidOperationException)
                {
                }
            }
        }

        _packets.Dispose();
        foreach (Page page in _pages)
        {
            page.Dispose();
        }

        _assets.Clear();
        _generationQueue.Clear();
        _ids.Clear();
        _recordings.Clear();
        _pages.Clear();
    }

    private static bool IsSimilarity(Matrix3x2 transform)
    {
        float a = (transform.M11 * transform.M11) + (transform.M12 * transform.M12);
        float b = (transform.M21 * transform.M21) + (transform.M22 * transform.M22);
        float dot = (transform.M11 * transform.M21) + (transform.M12 * transform.M22);
        return a > 0 && float.IsFinite(a) && MathF.Abs(a - b) <= a * 0.00001f && MathF.Abs(dot) <= a * 0.00001f;
    }

    private DrawList2D GetDrawingCore(GlyphRun2D run, float physicalScale, GlyphRunStyle2D? style, bool request)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(run);
        if (!float.IsFinite(physicalScale) || physicalScale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(physicalScale));
        }

        if (_ids.Count > _options.PacketCacheThreshold)
        {
            foreach (DrawingPacketId2D old in _ids.Values)
            {
                _packets.Release(old);
            }

            _ids.Clear();
            _recordings.Clear();
        }

        style ??= new();
        style.Validate();
        if (run.Paint.Root is not SolidPaintNode2D || run.Glyphs.Any(glyph => !IsSimilarity(glyph.Transform)))
        {
            return GetPathDrawing(run, style, physicalScale);
        }

        float band = MathF.Pow(2, MathF.Ceiling(MathF.Log2(physicalScale)));
        (GlyphRun2D Run, GlyphRunStyle2D Style, float Scale) key = (run, style, band);
        var ids = new List<DrawingPacketId2D>();
        for (int pass = style.HaloWidth > 0 ? 0 : 1; pass < 2; pass++)
        {
            foreach (GlyphPlacement2D glyph in run.Glyphs)
            {
                ids.Add(Resolve(glyph, run.Paint, style, physicalScale, pass, request));
            }
        }

        if (request)
        {
            StartQueued();
        }

        if (_recordings.TryGetValue(key, out Recording? previous) && previous.Ids.SequenceEqual(ids))
        {
            return previous.Content;
        }

        var canvas = new Canvas2D();
        canvas.Begin();
        int index = 0;
        for (int pass = style.HaloWidth > 0 ? 0 : 1; pass < 2; pass++)
        {
            foreach (GlyphPlacement2D glyph in run.Glyphs)
            {
                canvas.Save();
                canvas.ConcatTransform(glyph.Transform);
                canvas.DrawPacket(_packets, ids[index++]);
                canvas.Restore();
            }
        }

        DrawList2D content = canvas.End();
        if (_recordings.Count >= _options.MaxRecordings)
        {
            _recordings.Remove(_recordings.Keys.First());
        }

        _recordings[key] = new(ids.ToArray(), content);
        _builds++;
        return content;
    }

    private GlyphRunStyle2D ValidateRequest(GlyphRun2D run, float physicalScale, GlyphRunStyle2D? style)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(run);
        if (!float.IsFinite(physicalScale) || physicalScale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(physicalScale));
        }

        style ??= new();
        style.Validate();
        return style;
    }

    private Asset? GetAsset(GlyphPlacement2D glyph, PaintGraph2D paint, GlyphRunStyle2D style, float physicalScale, bool request, out int scalar)
    {
        scalar = -1;
        float scale = MathF.Sqrt((glyph.Transform.M11 * glyph.Transform.M11) + (glyph.Transform.M12 * glyph.Transform.M12));
        float radius = style.HaloWidth * 0.5f / Math.Max(scale, float.Epsilon);
        if (!_options.UseDistanceFields || glyph.Unicode is not { } unicode || !System.Text.Rune.IsValid(unicode.Scalar)
            || paint.Root is not SolidPaintNode2D || !IsSimilarity(glyph.Transform) || glyph.Shape.Rule != FillRule2D.NonZero
            || !MtsdfCacheKey2D.TryCreate(unicode.Source.CacheId, unicode.Scalar & ~(_options.UnicodeBlockSize - 1), scale * physicalScale, radius, out MtsdfCacheKey2D key)
            || (style.HaloWidth > 0 && (!glyph.Shape.ClosedContours || paint.Root is not SolidPaintNode2D { Color.A: 1 })))
        {
            return null;
        }

        Rect2D bounds = glyph.Shape.Outline.ControlBounds;
        long estimate = checked((long)_options.UnicodeBlockSize * _options.MaxCellSize * _options.MaxCellSize * 16);
        if (Math.Ceiling(bounds.Width * key.GenerationScale) + key.GenerationRange + 6 > _options.MaxCellSize
            || Math.Ceiling(bounds.Height * key.GenerationScale) + key.GenerationRange + 6 > _options.MaxCellSize
            || estimate > _options.MaxCpuBytes)
        {
            return null;
        }

        if (_assets.TryGetValue(key, out Asset? found))
        {
            scalar = unicode.Scalar;
            if (request)
            {
                _hits++;
            }

            return found;
        }

        if (_assets.Count >= _options.MaxUnicodeBlocks || _cpuBytes > _options.MaxCpuBytes - 256)
        {
            return null;
        }

        scalar = unicode.Scalar;
        if (!request)
        {
            return null;
        }

        var asset = new Asset
        {
            Bytes = 256,
            Reservation = estimate,
            Generate = () => UnicodeMtsdfBlock2D.Generate(unicode.Source, (int)key.FirstScalar, _options.UnicodeBlockSize, key.GenerationScale, key.GenerationRange, _options.MaxCellSize),
        };
        _assets.Add(key, asset);
        _generationQueue.Enqueue(asset);
        _cpuBytes += asset.Bytes;
        return asset;
    }

    private void StartQueued()
    {
        while (_activeGenerations < _options.MaxConcurrentGenerations && _generationQueue.TryPeek(out Asset? asset))
        {
            if (asset.Reservation > _options.MaxCpuBytes - _cpuBytes + asset.Bytes)
            {
                if (_activeGenerations == 0 && !_assets.Values.Any(value => value.Image is not null && !value.Ready && !value.Failed))
                {
                    _generationQueue.Dequeue();
                    asset.Generate = null;
                    asset.Failed = true;
                    continue;
                }

                break;
            }

            _generationQueue.Dequeue();
            _cpuBytes += asset.Reservation - asset.Bytes;
            asset.Bytes = asset.Reservation;
            asset.Job = Task.Run(asset.Generate!);
            asset.Generate = null;
            _activeGenerations++;
        }
    }

    private DrawList2D GetPathDrawing(GlyphRun2D run, GlyphRunStyle2D style, float scale)
    {
        var key = new PacketKey(run, style, 0, 2);
        if (!_ids.TryGetValue(key, out DrawingPacketId2D id))
        {
            id = _packets.Create(run.VectorContent(style));
            _ids.Add(key, id);
        }

        (GlyphRun2D Run, GlyphRunStyle2D Style, float Scale) recordingKey = (run, style, scale);
        if (_recordings.TryGetValue(recordingKey, out Recording? previous))
        {
            return previous.Content;
        }

        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.DrawPacket(_packets, id);
        DrawList2D content = canvas.End();
        if (_recordings.Count >= _options.MaxRecordings)
        {
            _recordings.Remove(_recordings.Keys.First());
        }

        _recordings[recordingKey] = new([id], content);
        _fallbacks += run.Glyphs.Count;
        _builds++;
        return content;
    }

    private DrawingPacketId2D Resolve(GlyphPlacement2D glyph, PaintGraph2D paint, GlyphRunStyle2D style, float physicalScale, int pass, bool request)
    {
        float scale = MathF.Sqrt((glyph.Transform.M11 * glyph.Transform.M11) + (glyph.Transform.M12 * glyph.Transform.M12));
        float radius = style.HaloWidth * 0.5f / Math.Max(scale, float.Epsilon);
        Asset? asset = GetAsset(glyph, paint, style, physicalScale, request, out int scalar);

        UnicodeMtsdfBlock2D.Cell? readyCell = asset is { Ready: true } && scalar >= 0 ? asset.Image!.Cells[scalar - asset.Image.FirstScalar] : null;
        bool matches = readyCell is not null && (ReferenceEquals(readyCell.Shape, glyph.Shape) || readyCell.Shape.Outline.Segments.SequenceEqual(glyph.Shape.Outline.Segments));
        PaintGraph2D selected = pass == 0 ? PaintGraph2D.Solid(style.HaloColor) : paint;
        bool ready = asset is { Ready: true } && matches;
        if (!ready)
        {
            _fallbacks++;
        }

        object identity = ready ? (object)(asset!, scalar) : glyph.Shape;
        object color = selected.Root is SolidPaintNode2D solid ? solid.Color : selected;
        var packetKey = new PacketKey(identity, color, pass == 0 ? radius : 0, pass);
        if (_ids.TryGetValue(packetKey, out DrawingPacketId2D id))
        {
            return id;
        }

        var canvas = new Canvas2D();
        canvas.Begin();
        if (ready)
        {
            DistanceFieldImage2D image = readyCell!.Image;
            var pattern = new ImagePattern2D { View = asset!.Page!.View, Source = asset!.Image!.Source(scalar), PatternToLocal = Matrix3x2.CreateScale(1 / image.PixelsPerUnit) * Matrix3x2.CreateTranslation(image.PlaneBounds.X, image.PlaneBounds.Y) };
            var field = PaintGraph2D.DistanceField(pattern, image.DistanceRange, selected, DistanceFieldMode2D.Mtsdf, new() { Boundary = pass == 0 ? DistanceFieldBoundary2D.TrueDistance : DistanceFieldBoundary2D.MultiChannel, OutsetTexels = pass == 0 ? radius * image.PixelsPerUnit : 0, Sampler = asset.Page.Sampler, ImmutableContent = true });
            canvas.FillRect(image.PlaneBounds, field);
        }
        else if (pass == 0)
        {
            canvas.StrokePath(glyph.Shape.Outline, selected, new() { Width = radius * 2, Join = LineJoin2D.Round });
        }
        else
        {
            canvas.FillPath(glyph.Shape.Outline, selected, glyph.Shape.Rule);
        }

        id = _packets.Create(canvas.End(), ready ? asset!.Page : null);
        _ids.Add(packetKey, id);
        return id;
    }

    private sealed record PacketKey(object Asset, object Paint, float Radius, int Pass);

    private sealed record Recording(DrawingPacketId2D[] Ids, DrawList2D Content);

    private sealed class Asset
    {
        internal Func<UnicodeMtsdfBlock2D>? Generate { get; set; }

        internal long Reservation { get; init; }

        internal Task<UnicodeMtsdfBlock2D>? Job { get; set; }

        internal UnicodeMtsdfBlock2D? Image { get; set; }

        internal long Bytes { get; set; }

        internal Page? Page { get; set; }

        internal int Cursor { get; set; }

        internal bool Ready { get; set; }

        internal bool Failed { get; set; }
    }

    private sealed class Page : IDrawingResourceLeaseSource2D, IDisposable
    {
        private int _references = 1;
        private int _disposed;

        internal Page(IGraphicDevice device, int width, int height)
        {
            Texture = device.CreateTexture(new() { Width = (uint)width, Height = (uint)height, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.Sampled | TextureUsage.CopyDestination });
            IGraphicsTextureView? view = null;
            try
            {
                view = Texture.CreateView();
                Sampler = device.CreateSampler(new() { MinFilter = FilterMode.Linear, MagFilter = FilterMode.Linear, MipmapFilter = FilterMode.Nearest, AddressU = AddressMode.ClampToEdge, AddressV = AddressMode.ClampToEdge, LodMaxClamp = 0 });
                View = view;
            }
            catch
            {
                view?.Dispose();
                Texture.Dispose();
                throw;
            }
        }

        internal IGraphicsTexture Texture { get; }

        internal IGraphicsTextureView View { get; }

        internal IGraphicsSampler Sampler { get; }

        internal bool Initialized { get; set; }

        public IDisposable Retain()
        {
            if (Volatile.Read(ref _references) <= 0)
            {
                throw new ObjectDisposedException(nameof(Page));
            }

            Interlocked.Increment(ref _references);
            return new PageLease(this);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                Release();
            }
        }

        private void Release()
        {
            if (Interlocked.Decrement(ref _references) == 0)
            {
                Sampler.Dispose();
                View.Dispose();
                Texture.Dispose();
            }
        }

        private sealed class PageLease(Page page) : IDisposable
        {
            private Page? _page = page;

            public void Dispose() => Interlocked.Exchange(ref _page, null)?.Release();
        }
    }
}
