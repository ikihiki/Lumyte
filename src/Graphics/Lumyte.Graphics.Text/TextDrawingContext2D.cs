using System.Diagnostics;
using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Text;

/// <summary>Owns coverage and MTSDF atlas textures and emits only ordinary immutable 2D packet references.</summary>
/// <remarks>Use sequentially on the drawing owner thread. Dispose scene and renderer consumers before the context.</remarks>
public sealed partial class TextDrawingContext2D : IAsyncDisposable
{
    private readonly IGraphicDevice _device;
    private readonly TextDrawingOptions2D _options;
    private readonly DrawingPacketStore2D _packets = new();
    private readonly Dictionary<MtsdfCacheKey2D, Asset> _assets = [];
    private readonly Dictionary<PacketKey, DrawingPacketId2D> _ids = [];
    private readonly Dictionary<PreparationKey, Recording> _recordings = [];
    private readonly Queue<PreparationKey> _recordingOrder = [];
    private readonly List<Page> _pages = [];
    private readonly AtlasSampler _atlasSampler = new();
    private readonly Queue<Asset> _generationQueue = new();
    private readonly List<Asset> _generating = [];
    private readonly List<Asset> _staged = [];
    private Canvas2D? _spareCanvas;
    private int _residentGlyphs;
    private int _coverageBlocks;
    private long _cpuBytes;
    private long _gpuBytes;
    private long _generated;
    private long _sourceTicks;
    private long _rasterTicks;
    private long _packTicks;
    private long _generationWaitTicks;
    private long _uploadRecordTicks;
    private long _uploadSubmitTicks;
    private long _uploadWaitTicks;
    private long _publishTicks;
    private long _batchTicks;
    private long _hits;
    private long _fallbacks;
    private long _uploaded;
    private long _builds;
    private bool _disposed;
    private TextureFormat? _coverageFormat;

    /// <summary>Initializes a new instance of the <see cref="TextDrawingContext2D"/> class.</summary>
    /// <param name="device">The device used by consuming 2D sessions.</param>
    /// <param name="options">Positive image and concurrency limits.</param>
    public TextDrawingContext2D(IGraphicDevice device, TextDrawingOptions2D? options = null)
    {
        ArgumentNullException.ThrowIfNull(device);
        _device = device;
        _options = options ?? new();
        TextModelValidation2D.EnumValue(_options.Quality, nameof(options));
        ArgumentOutOfRangeException.ThrowIfLessThan(_options.UnicodeBlockSize, 16);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(_options.UnicodeBlockSize, 256);
        if ((_options.UnicodeBlockSize & (_options.UnicodeBlockSize - 1)) != 0)
        {
            throw new ArgumentException("Unicode block sizes must be powers of two.", nameof(options));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(_options.MaxCellSize, 16);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(_options.MaxCellSize, 256);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(_options.MaxCpuBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(_options.AtlasPageSize);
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
        UploadSubmissions = _uploadSubmissions,
        UploadCopies = _uploadCopies,
        StagingBytes = (long)(_upload?.SizeInBytes ?? 0),
        PendingBlocks = _generationQueue.Count + _generating.Count + _staged.Count,
        ResidentGlyphs = _residentGlyphs,
        Pages = _pages.Count,
        CoverageBlocks = _coverageBlocks,
        CpuBytes = _cpuBytes,
        GpuBytes = _gpuBytes,
        RunBuilds = _builds,
        SourceMilliseconds = Stopwatch.GetElapsedTime(0, _sourceTicks).TotalMilliseconds,
        RasterMilliseconds = Stopwatch.GetElapsedTime(0, _rasterTicks).TotalMilliseconds,
        PackMilliseconds = Stopwatch.GetElapsedTime(0, _packTicks).TotalMilliseconds,
        GenerationWaitMilliseconds = Stopwatch.GetElapsedTime(0, _generationWaitTicks).TotalMilliseconds,
        UploadRecordMilliseconds = Stopwatch.GetElapsedTime(0, _uploadRecordTicks).TotalMilliseconds,
        UploadSubmitMilliseconds = Stopwatch.GetElapsedTime(0, _uploadSubmitTicks).TotalMilliseconds,
        UploadWaitMilliseconds = Stopwatch.GetElapsedTime(0, _uploadWaitTicks).TotalMilliseconds,
        PublishMilliseconds = Stopwatch.GetElapsedTime(0, _publishTicks).TotalMilliseconds,
        BatchMilliseconds = Stopwatch.GetElapsedTime(0, _batchTicks).TotalMilliseconds,
    };

    /// <summary>Polls completed CPU jobs, transfers bounded ready regions, and publishes complete queued recordings.</summary>
    /// <param name="cancellationToken">Cancels before admitting a transfer.</param>
    /// <returns>Completion after admitted GPU transfers are safe to publish.</returns>
    public async ValueTask AdvanceAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        await CollectGenerationsAsync().ConfigureAwait(false);
        await UploadAndPublishAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Gets ordinary reusable packet commands for a shaped run at the requested physical scale.</summary>
    /// <param name="run">The text-owned shaped glyph snapshot.</param>
    /// <param name="physicalScale">The finite positive run-to-pixel scale.</param>
    /// <param name="style">Optional round halo.</param>
    /// <returns>The same immutable recording while resolved packet identities remain unchanged.</returns>
    /// <remarks>Insert these borrowed commands before recording or publishing other drawings.
    /// Use <see cref="AcquireDrawingAsync"/> to keep a complete drawing across cache turnover.</remarks>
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

        await CompleteUploadAsync().ConfigureAwait(false);
        _upload?.Dispose();
        _upload = null;
        _disposed = true;
        foreach (Asset asset in _generating)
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

        foreach (PreparedDrawing drawing in _preparedDrawings.Values)
        {
            drawing.Lease?.Dispose();
        }

        _packets.Dispose();
        foreach (Page page in _pages)
        {
            page.Dispose();
        }

        _assets.Clear();
        _generationQueue.Clear();
        _generating.Clear();
        _staged.Clear();
        _ids.Clear();
        _recordings.Clear();
        _recordingOrder.Clear();
        _spareCanvas = null;
        _pendingDrawings.Clear();
        _preparedDrawings.Clear();
        _publicationOrder.Clear();
        _pages.Clear();
    }

    private static bool IsSimilarity(Matrix3x2 transform)
    {
        float a = (transform.M11 * transform.M11) + (transform.M12 * transform.M12);
        float b = (transform.M21 * transform.M21) + (transform.M22 * transform.M22);
        float dot = (transform.M11 * transform.M21) + (transform.M12 * transform.M22);
        return a > 0 && float.IsFinite(a) && MathF.Abs(a - b) <= a * 0.00001f && MathF.Abs(dot) <= a * 0.00001f;
    }

    // Keep the closure on the cache miss path only.
    private static Func<UnicodeTextAtlasBlock2D> CreateGenerator(UnicodeGlyphSource2D source, int firstScalar, int count, MtsdfCacheKey2D key, int cellLimit, TextureFormat format)
        => () => UnicodeTextAtlasBlock2D.Generate(source, firstScalar, count, key, cellLimit, format);

    private async ValueTask CollectGenerationsAsync()
    {
        for (int i = 0; i < _generating.Count;)
        {
            Asset asset = _generating[i];
            if (asset.Job is not { IsCompleted: true } job)
            {
                i++;
                continue;
            }

            try
            {
                asset.Image = await job.ConfigureAwait(false);
                _sourceTicks += asset.Image.SourceTicks;
                _rasterTicks += asset.Image.RasterTicks;
                _packTicks += asset.Image.PackTicks;
                _staged.Add(asset);
                _generated++;
            }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or InvalidOperationException)
            {
                asset.Failed = true;
            }

            asset.Job = null;
            _generating.RemoveAt(i);
            _cpuBytes -= asset.Bytes;
            asset.Bytes = asset.Image?.Pixels.Length ?? 256;
            _cpuBytes += asset.Bytes;
        }

        StartQueued();
    }

    private async ValueTask UploadAndPublishAsync(CancellationToken cancellationToken, HashSet<Publication>? batch = null)
    {
        // A path-only or already resident batch can publish without flushing another item's staged data.
        if (batch is null || _uploadSubmission is not null || (_staged.Count > 0 && HasBatchDependencies(batch)))
        {
            await UploadReadyAsync(cancellationToken).ConfigureAwait(false);
            StartQueued();
        }

        if (_pendingDrawings.Count > 0)
        {
            long publishStart = Stopwatch.GetTimestamp();
            PublishPreparedDrawings(cancellationToken, batch);
            _publishTicks += Stopwatch.GetTimestamp() - publishStart;
        }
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
            RetainPublishedDrawings();
            foreach (DrawingPacketId2D old in _ids.Values)
            {
                _packets.Release(old);
            }

            _ids.Clear();
            _recordings.Clear();
            _recordingOrder.Clear();
        }

        style ??= _defaultStyle;
        style.Validate();
        if (run.Paint.Root is not SolidPaintNode2D solid)
        {
            return GetPathDrawing(run, style, physicalScale);
        }

        IReadOnlyList<GlyphPlacement2D> glyphs = run.Glyphs;
        for (int i = 0; i < glyphs.Count; i++)
        {
            if (!IsSimilarity(glyphs[i].Transform))
            {
                return GetPathDrawing(run, style, physicalScale);
            }
        }

        float band = MathF.Pow(2, MathF.Ceiling(MathF.Log2(physicalScale)));
        var key = new PreparationKey(run, style, band);
        _recordings.TryGetValue(key, out Recording? previous);
        int firstPass = style.HaloWidth > 0 ? 0 : 1;
        DrawingPacketId2D[] ids = previous?.Ids ?? new DrawingPacketId2D[glyphs.Count * (2 - firstPass)];
        int index = 0;
        for (int pass = firstPass; pass < 2; pass++)
        {
            for (int i = 0; i < glyphs.Count; i++, index++)
            {
                DrawingPacketId2D id = Resolve(glyphs[i], run.Paint, solid.Color, style, physicalScale, pass, request);
                if (ids[index] == id)
                {
                    continue;
                }

                // A pending block can replace a path with an atlas packet. Copy only on the
                // first change, keeping the previous recording valid if resolution fails.
                if (ReferenceEquals(ids, previous?.Ids))
                {
                    ids = (DrawingPacketId2D[])ids.Clone();
                }

                ids[index] = id;
            }
        }

        if (request)
        {
            StartQueued();
        }

        if (previous is not null && ReferenceEquals(ids, previous.Ids))
        {
            return previous.Content;
        }

        Canvas2D canvas = BeginDrawing();
        index = 0;
        for (int pass = firstPass; pass < 2; pass++)
        {
            for (int i = 0; i < glyphs.Count; i++)
            {
                canvas.Save();
                canvas.ConcatTransform(glyphs[i].Transform);
                canvas.DrawPacket(_packets, ids[index++]);
                canvas.Restore();
            }
        }

        return StoreRecording(key, ids, EndDrawing(canvas));
    }

    private Canvas2D BeginDrawing()
    {
        Canvas2D canvas = _spareCanvas ?? new();
        _spareCanvas = null;
        canvas.Begin();
        return canvas;
    }

    private DrawList2D EndDrawing(Canvas2D canvas)
    {
        // Only successfully completed recordings can return a reset canvas for reuse.
        DrawList2D content = canvas.End();
        _spareCanvas = canvas;
        return content;
    }

    private DrawList2D StoreRecording(PreparationKey key, DrawingPacketId2D[] ids, DrawList2D content)
    {
        // Replacing fallback packets for an existing run preserves its position in the FIFO.
        if (!_recordings.ContainsKey(key))
        {
            if (_recordings.Count >= _options.MaxRecordings)
            {
                _recordings.Remove(_recordingOrder.Dequeue());
            }

            _recordingOrder.Enqueue(key);
        }

        _recordings[key] = new(ids, content);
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

    private TextureFormat ResolveCoverageFormat()
    {
        try
        {
            if (_device.GetTextureCopyLayout(TextureFormat.Rg8Unorm).BytesPerTexel == 2)
            {
                return TextureFormat.Rg8Unorm;
            }
        }
        catch (NotSupportedException)
        {
            // Optional two-channel storage is unavailable on this backend.
        }

        return TextureFormat.Rgba8Unorm;
    }

    private Asset? GetAsset(GlyphPlacement2D glyph, PaintGraph2D paint, GlyphRunStyle2D style, float physicalScale, bool request, out int scalar)
    {
        scalar = -1;
        float scale = MathF.Sqrt((glyph.Transform.M11 * glyph.Transform.M11) + (glyph.Transform.M12 * glyph.Transform.M12));
        float radius = style.HaloWidth * 0.5f / Math.Max(scale, float.Epsilon);
        if (!_options.UseDistanceFields || glyph.Unicode is not { } unicode || !System.Text.Rune.IsValid(unicode.Scalar)
            || paint.Root is not SolidPaintNode2D || !IsSimilarity(glyph.Transform) || glyph.Shape.Rule != FillRule2D.NonZero)
        {
            return null;
        }

        TextRenderingQuality2D quality = style.Quality ?? _options.Quality;
        Rect2D bounds = glyph.Shape.Outline.ControlBounds;
        float density = scale * physicalScale;
        float inkSize = Math.Max(bounds.Width, bounds.Height) * density;
        int firstScalar = unicode.Scalar & ~(_options.UnicodeBlockSize - 1);
        int coverageLimit = Math.Min(_options.MaxCellSize, 64);
        MtsdfCacheKey2D key = default;
        bool coverage = (quality == TextRenderingQuality2D.Fast || (quality == TextRenderingQuality2D.Auto && inkSize <= 24))
            && glyph.Shape.ClosedContours
            && MtsdfCacheKey2D.TryCreateCoverage(unicode.Source.CacheId, firstScalar, density, style.HaloWidth * physicalScale * 0.5f, out key)
            && ((Math.Max(bounds.Width, bounds.Height) * key.GenerationScale) + (2 * MathF.Ceiling(key.CoverageRadius)) + 6 <= coverageLimit);
        if (!coverage && ((style.HaloWidth > 0 && (!glyph.Shape.ClosedContours || paint.Root is not SolidPaintNode2D { Color.A: 1 }))
            || !MtsdfCacheKey2D.TryCreate(unicode.Source.CacheId, firstScalar, density, radius, out key)))
        {
            return null;
        }

        int cellLimit = coverage ? coverageLimit : _options.MaxCellSize;
        long estimate = checked((long)_options.UnicodeBlockSize * cellLimit * cellLimit * 16);
        if ((!coverage && (Math.Ceiling(bounds.Width * key.GenerationScale) + key.GenerationRange + 6 > _options.MaxCellSize
            || Math.Ceiling(bounds.Height * key.GenerationScale) + key.GenerationRange + 6 > _options.MaxCellSize))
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

        TextureFormat format = coverage ? _coverageFormat ??= ResolveCoverageFormat() : TextureFormat.Rgba8Unorm;
        var asset = new Asset
        {
            Bytes = 256,
            Reservation = estimate,
            IsCoverage = coverage,
            Generate = CreateGenerator(unicode.Source, firstScalar, _options.UnicodeBlockSize, key, cellLimit, format),
        };
        _assets.Add(key, asset);
        _generationQueue.Enqueue(asset);
        _cpuBytes += asset.Bytes;
        return asset;
    }

    private void StartQueued()
    {
        while (_generating.Count < _options.MaxConcurrentGenerations && _generationQueue.TryPeek(out Asset? asset))
        {
            if (asset.Reservation > _options.MaxCpuBytes - _cpuBytes + asset.Bytes)
            {
                if (_generating.Count == 0 && _staged.Count == 0)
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
            _generating.Add(asset);
        }
    }

    private DrawList2D GetPathDrawing(GlyphRun2D run, GlyphRunStyle2D style, float scale)
    {
        var key = new PacketKey(run, -1, default, 0, 2, style);
        if (!_ids.TryGetValue(key, out DrawingPacketId2D id))
        {
            id = _packets.Create(run.VectorContent(style));
            _ids.Add(key, id);
        }

        var recordingKey = new PreparationKey(run, style, scale);
        if (_recordings.TryGetValue(recordingKey, out Recording? previous))
        {
            return previous.Content;
        }

        Canvas2D canvas = BeginDrawing();
        canvas.DrawPacket(_packets, id);
        DrawList2D content = EndDrawing(canvas);
        _fallbacks += run.Glyphs.Count;
        return StoreRecording(recordingKey, [id], content);
    }

    private DrawingPacketId2D Resolve(GlyphPlacement2D glyph, PaintGraph2D paint, SRgba<float> color, GlyphRunStyle2D style, float physicalScale, int pass, bool request)
    {
        float scale = MathF.Sqrt((glyph.Transform.M11 * glyph.Transform.M11) + (glyph.Transform.M12 * glyph.Transform.M12));
        float radius = style.HaloWidth * 0.5f / Math.Max(scale, float.Epsilon);
        Asset? asset = GetAsset(glyph, paint, style, physicalScale, request, out int scalar);

        UnicodeTextAtlasBlock2D.Cell? readyCell = asset is { Ready: true } && scalar >= 0 ? asset.Image!.Cells[scalar - asset.Image.FirstScalar] : null;
        bool matches = readyCell is not null && (ReferenceEquals(readyCell.Shape, glyph.Shape) || readyCell.Shape.Outline.Segments.SequenceEqual(glyph.Shape.Outline.Segments));
        bool ready = asset is { Ready: true } && matches;
        if (!ready)
        {
            _fallbacks++;
        }

        var packetKey = new PacketKey(ready ? asset! : glyph.Shape, ready ? scalar : -1, pass == 0 ? style.HaloColor : color, pass == 0 ? radius : 0, pass);
        if (_ids.TryGetValue(packetKey, out DrawingPacketId2D id))
        {
            return id;
        }

        PaintGraph2D selected = pass == 0 ? PaintGraph2D.Solid(style.HaloColor) : paint;
        Canvas2D canvas = BeginDrawing();
        if (ready)
        {
            UnicodeTextAtlasBlock2D.CellImage image = readyCell!.Image;
            var pattern = new ImagePattern2D { View = asset!.Page!.View, Source = asset.Image!.Source(scalar, asset.OriginX, asset.OriginY), PatternToLocal = Matrix3x2.CreateScale(1 / image.PixelsPerUnit) * Matrix3x2.CreateTranslation(image.PlaneBounds.X, image.PlaneBounds.Y) };
            PaintGraph2D field = asset.IsCoverage
                ? PaintGraph2D.CoverageMask(pattern, pass == 0 ? CoverageChannel2D.Green : CoverageChannel2D.Red, selected, asset.Page.Sampler, immutableContent: true)
                : PaintGraph2D.DistanceField(pattern, image.DistanceRange, selected, DistanceFieldMode2D.Mtsdf, new DistanceFieldDrawOptions2D()
                {
                    Boundary = pass == 0 ? DistanceFieldBoundary2D.TrueDistance : DistanceFieldBoundary2D.MultiChannel,
                    OutsetTexels = pass == 0 ? radius * image.PixelsPerUnit : 0,
                    Sampler = asset.Page.Sampler,
                    ImmutableContent = true,
                });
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

        id = _packets.Create(EndDrawing(canvas), ready ? asset!.Page : null);
        _ids.Add(packetKey, id);
        return id;
    }

    private readonly record struct PacketKey(object Source, int Scalar, SRgba<float> Color, float Radius, int Pass, GlyphRunStyle2D? PathStyle = null);

    private sealed record Recording(DrawingPacketId2D[] Ids, DrawList2D Content);

    private sealed class Asset
    {
        internal Func<UnicodeTextAtlasBlock2D>? Generate { get; set; }

        internal long Reservation { get; init; }

        internal bool IsCoverage { get; init; }

        internal Task<UnicodeTextAtlasBlock2D>? Job { get; set; }

        internal UnicodeTextAtlasBlock2D? Image { get; set; }

        internal long Bytes { get; set; }

        internal Page? Page { get; set; }

        internal int OriginX { get; set; }

        internal int OriginY { get; set; }

        internal int Cursor { get; set; }

        internal bool Ready { get; set; }

        internal bool Failed { get; set; }
    }

    // The owner thread acquires one reference per page after creating the view.
    // Retained packets may release pages on other threads after the context closes.
    private sealed class AtlasSampler
    {
        private IGraphicsSampler? _sampler;
        private int _pages;

        internal IGraphicsSampler Acquire(IGraphicDevice device)
        {
            IGraphicsSampler sampler = _sampler ??= device.CreateSampler(new() { MinFilter = FilterMode.Linear, MagFilter = FilterMode.Linear, MipmapFilter = FilterMode.Nearest, AddressU = AddressMode.ClampToEdge, AddressV = AddressMode.ClampToEdge, LodMaxClamp = 0 });
            Interlocked.Increment(ref _pages);
            return sampler;
        }

        internal void Release()
        {
            if (Interlocked.Decrement(ref _pages) == 0)
            {
                _sampler!.Dispose();
                _sampler = null;
            }
        }
    }

    private sealed class Page : IDrawingResourceLeaseSource2D, IDisposable
    {
        private readonly AtlasSampler _atlasSampler;
        private int _x;
        private int _y;
        private int _rowHeight;
        private int _references = 1;
        private int _disposed;

        internal Page(IGraphicDevice device, int width, int height, TextureFormat format, AtlasSampler atlasSampler)
        {
            Texture = device.CreateTexture(new() { Width = (uint)width, Height = (uint)height, Format = format, Usage = TextureUsage.Sampled | TextureUsage.CopyDestination });
            IGraphicsTextureView? view = null;
            try
            {
                view = Texture.CreateView();
                _atlasSampler = atlasSampler;
                Sampler = atlasSampler.Acquire(device);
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

        // Allocate whole Unicode ranges. Published blocks keep their coordinates for the page lifetime.
        internal bool TryPlace(Asset asset, UnicodeTextAtlasBlock2D image)
        {
            int x = _x, y = _y;
            if (x + image.Width > Texture.Width)
            {
                x = 0;
                y += _rowHeight;
            }

            if (image.Width > Texture.Width || y + image.Height > Texture.Height)
            {
                return false;
            }

            asset.Page = this;
            asset.OriginX = x;
            asset.OriginY = y;
            _rowHeight = Math.Max(y == _y ? _rowHeight : 0, image.Height);
            _x = x + image.Width;
            _y = y;
            return true;
        }

        private void Release()
        {
            if (Interlocked.Decrement(ref _references) == 0)
            {
                _atlasSampler.Release();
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
