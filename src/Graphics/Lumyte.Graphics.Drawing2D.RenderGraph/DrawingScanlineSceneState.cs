using System.Buffers;
using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

// The same renderer owner, scene identities, completion acknowledgment and session
// budget as the standard policy. Only private raster preparation and recording differ.
internal sealed class DrawingScanlineSceneState : IDrawingSceneComponentState2D
{
    private readonly GraphicsRendererStorage _owner;
    private readonly long _coverageCacheLimit;
    private readonly DrawingTilingOptions2D? _tiling;
    private readonly DrawingRetainedSceneState _standard;
    private readonly GraphicsRendererStorage _standardOwner;
    private readonly Dictionary<DrawingNodeId2D, Asset> _nodes = [];
    private readonly HashSet<DrawingNodeId2D> _visible = [];
    private readonly List<IDisposable> _sharedGrowth = [];
    private readonly List<CoverageWaveOwner> _coverageWaves = [];
    private DrawingScene2D? _scene;
    private FillMethodRenderer2D? _sharedFill;
    private StrokeMethodRenderer2D? _sharedStroke;
    private TextureDesc? _description;
    private IDisposable? _sharedBudget;
    private long _strokeScratchBytes;
    private long _coverageCacheBytes;
    private bool _coverageWavesUnsupported;
    private Admission? _admission;
    private IGraphicsCommandBuffer? _recorded;

    internal DrawingScanlineSceneState(GraphicsRendererStorage owner, DrawingTilingOptions2D? tiling = null, long maxCachedCoverageBytes = 0)
    {
        _owner = owner;
        _coverageCacheLimit = maxCachedCoverageBytes;
        _tiling = tiling;
        _standardOwner = owner.CreateIndependent();
        _standard = new(_standardOwner);
    }

    public void Dispose()
    {
        if (_scene is not null)
        {
            _scene.NodeInvalidated -= Remove;
            _scene = null;
        }

        ClearCoverageWaves();
        foreach (Asset asset in _nodes.Values)
        {
            asset.Dispose();
        }

        _nodes.Clear();
        _standard.Dispose();
        _standardOwner.Release();
        _sharedStroke?.Dispose();
        _sharedFill?.Dispose();
        _sharedBudget?.Dispose();
        ClearSharedGrowth();
        _sharedStroke = null;
        _sharedFill = null;
        _sharedBudget = null;
    }

    public void Recorded(IGraphicsCommandBuffer commands)
    {
        _recorded = commands;
        _standard.Recorded(commands);
    }

    public bool Complete(IGraphicsCommandBuffer commands)
    {
        if (!ReferenceEquals(commands, _recorded))
        {
            return false;
        }

        _standard.Complete(commands);
        if (_admission is { Completed: false } admission)
        {
            foreach (Request request in admission.Requests.Where(request => request.Recorded))
            {
                request.Asset!.Renderer.CompleteSceneFrame();
            }

            foreach (FillMethodRenderer2D.CoverageWave wave in admission.Waves)
            {
                wave.Reset();
            }

            admission.Completed = true;
            WriteCoverageDiagnostics(admission);
        }

        _recorded = null;
        return true;
    }

    public void Append(GraphicsPipelineBuilder builder, DrawingComponentScene2D source, DrawingTarget2D target, DrawingPipelineResources2D resources, DeviceCaps caps, CancellationToken token, Predicate<DrawingSceneEntry2D>? select = null)
    {
        // Switching from the output to a sampled raster-cache attachment leaves the coverage grid unchanged.
        TextureDesc description = target.Description with { Usage = TextureUsage.RenderAttachment };
        if (!ReferenceEquals(_scene, source.Scene) || _description != description)
        {
            if (_scene is not null)
            {
                _scene.NodeInvalidated -= Remove;
            }

            ClearCoverageWaves();
            foreach (DrawingNodeId2D node in _nodes.Keys.ToArray())
            {
                Remove(node);
            }

            _sharedStroke?.Dispose();
            _sharedFill?.Dispose();
            _sharedBudget?.Dispose();
            ClearSharedGrowth();
            _sharedStroke = null;
            _sharedFill = null;
            _sharedBudget = null;
            _scene = source.Scene;
            _scene.NodeInvalidated += Remove;
            _description = description;
            _coverageWavesUnsupported = false;
        }

        IReadOnlyList<DrawingSceneEntry2D> entries = source.Entries;
        _visible.Clear();
        foreach (DrawingSceneEntry2D entry in entries.Where(entry => entry.Visible))
        {
            _visible.Add(entry.Node);
        }

        var live = new HashSet<DrawingNodeId2D>(entries.Select(entry => entry.Node));
        foreach (DrawingNodeId2D node in _nodes.Keys.Where(node => !live.Contains(node)).ToArray())
        {
            Remove(node);
        }

        GraphicsPipelineTexture texture = target.Image.Linked ?? builder.GetOrImportTexture(target.Image.Texture, target.Image.InitialState, target.Image.InitialScope);
        if (target.LoadOp == AttachmentLoadOp.Clear)
        {
            LRgba<double> color = target.ClearColor.ToLinear<double>().PremultiplyLinear<double>();
            builder.AddPass("drawing2d.scanline-clear", context =>
            {
                using GraphicsPipelineRenderEncoder encoder = context.BeginRenderPass(new() { ColorAttachments = [new() { Texture = texture, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(color.R, color.G, color.B, color.A) }] });
                encoder.End();
            }).UseTexture(texture, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), discard: true);
        }

        Admission admission;
        if (_admission is { } current && current.Builder.TryGetTarget(out GraphicsPipelineBuilder? previous) && ReferenceEquals(previous, builder))
        {
            admission = current;
        }
        else
        {
            admission = new(this, builder.Device!, target, builder);
            _admission = admission;
            if (_coverageCacheLimit != 0)
            {
                admission.CoveragePass = builder.AddPass("drawing2d.scanline-coverage", context => admission.RecordCoverage(context.Commands));
            }

            builder.Retain(admission);
        }

        int index = 0;
        foreach (DrawingSceneEntry2D entry in entries)
        {
            if (!entry.Visible || entry.Content.Count == 0 || (select is not null && !select(entry)))
            {
                continue;
            }

            if (!Eligible(entry))
            {
                _standard.Append(builder, source, target with { LoadOp = AttachmentLoadOp.Load }, resources, caps, token, candidate => candidate.Node == entry.Node);
                continue;
            }

            var request = new Request(entry);
            request.Pass = builder.AddPass($"drawing2d.gpu-scanline-{index++}", context =>
            {
                token.ThrowIfCancellationRequested();
                Asset asset = request.Asset ?? throw new InvalidOperationException("GPU scanline preparation did not complete.");
                IGraphicsTextureView view = context.CreateTextureView(texture);
                Matrix3x2 pixels = Matrix3x2.CreateScale(target.PixelScale) * Matrix3x2.CreateTranslation(-target.PixelOrigin);
                Matrix3x2 presentation = asset.Placed ? asset.Inverse * entry.Transform * pixels : Matrix3x2.Identity;
                asset.Renderer.RecordPreparedAsync(context.Commands, view, presentation, Scissor(entry, target)).GetAwaiter().GetResult();
                request.Recorded = true;
                request.CacheHits = asset.Renderer.CoverageCacheHits;
                request.ComputeBatches = asset.Renderer.CoverageComputeBatches;
                request.Dispatches = asset.Renderer.CoverageDispatches;
            }).UseTexture(texture, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite));
            if (admission.CoveragePass is { } coveragePass)
            {
                request.Pass.DependsOn(coveragePass);
            }

            admission.Requests.Add(request);
        }
    }

    private static void AppendDiagnostic<T>(string path, T data, Action<Utf8JsonWriter, T> writeFields)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("completedTimestamp", Stopwatch.GetTimestamp());
            writeFields(writer, data);
            writer.WriteEndObject();
        }

        buffer.Write(Environment.NewLine.Length == 2 ? "\r\n"u8 : "\n"u8);
        File.AppendAllBytes(path, buffer.WrittenSpan);
    }

    private static bool Eligible(DrawingSceneEntry2D entry)
    {
        bool placed = entry.LocalGeometryBounds is { Width: > 0, Height: > 0 } && entry.ViewportBounds is not null;
        Matrix3x2 geometry = placed ? entry.LocalGeometryTransform ?? Matrix3x2.Identity : entry.Transform;
        return entry.Content.Commands.All(command => (command is FillPathCommand2D { Paint.Root: SolidPaintNode2D } or StrokePathCommand2D { Paint.Root: SolidPaintNode2D })
            && command.State.Clip.Elements.All(clip =>
            {
                Matrix3x2 transform = clip.Transform * geometry;
                return Rectangle(clip.Path) && transform.M12 == 0 && transform.M21 == 0 && !clip.UnionWithPrevious;
            }))
            && entry.Clips.All(clip => !clip.DeviceSpace && Rectangle(clip.Path) && clip.Transform.M12 == 0 && clip.Transform.M21 == 0)
            && (entry.GeometryClip is null || (Rectangle(entry.GeometryClip) && geometry.M12 == 0 && geometry.M21 == 0));
    }

    private static bool Rectangle(Path2D path)
        => path.Segments.Count == 5 && path.Segments[0].Verb == PathVerb2D.Move && path.Segments[^1].Verb == PathVerb2D.Close
        && path.Segments.Skip(1).Take(3).All(segment => segment.Verb == PathVerb2D.Line)
        && path.Segments.Take(4).Select(segment => segment.P0.X).Distinct().Count() == 2
        && path.Segments.Take(4).Select(segment => segment.P0.Y).Distinct().Count() == 2;

    private static ScissorRect Scissor(DrawingSceneEntry2D entry, DrawingTarget2D target)
    {
        Vector2 minimum = Vector2.Zero;
        Vector2 maximum = target.TileScissor is { } clipSize ? new(clipSize.Width, clipSize.Height) : new(target.Description.Width, target.Description.Height);
        Matrix3x2 pixels = Matrix3x2.CreateScale(target.PixelScale) * Matrix3x2.CreateTranslation(-target.PixelOrigin);
        foreach (DrawingSceneClip2D clip in entry.Clips)
        {
            Matrix3x2 transform = clip.Transform * pixels;
            Vector2 low = new(float.PositiveInfinity), high = new(float.NegativeInfinity);
            foreach (PathSegment2D segment in clip.Path.Segments.Take(4))
            {
                var point = Vector2.Transform(segment.P0, transform);
                low = Vector2.Min(low, point);
                high = Vector2.Max(high, point);
            }

            minimum = Vector2.Max(minimum, low);
            maximum = Vector2.Min(maximum, high);
        }

        if (entry.LocalGeometryBounds is { } bounds)
        {
            Matrix3x2 transform = entry.Transform * pixels;
            Vector2 low = new(float.PositiveInfinity), high = new(float.NegativeInfinity);
            foreach (Vector2 corner in new[] { new Vector2(bounds.X, bounds.Y), new Vector2(bounds.X + bounds.Width, bounds.Y), new Vector2(bounds.X, bounds.Y + bounds.Height), new Vector2(bounds.X + bounds.Width, bounds.Y + bounds.Height) })
            {
                var point = Vector2.Transform(corner, transform);
                low = Vector2.Min(low, point);
                high = Vector2.Max(high, point);
            }

            minimum = Vector2.Max(minimum, low);
            maximum = Vector2.Min(maximum, high);
        }

        uint x = (uint)Math.Clamp(Math.Floor(minimum.X), 0, target.Description.Width);
        uint y = (uint)Math.Clamp(Math.Floor(minimum.Y), 0, target.Description.Height);
        uint right = (uint)Math.Clamp(Math.Ceiling(maximum.X), x, target.Description.Width);
        uint bottom = (uint)Math.Clamp(Math.Ceiling(maximum.Y), y, target.Description.Height);
        return new(x, y, right - x, bottom - y);
    }

    // Raster grids need the actual maximum singular value. The flattening bound
    // is deliberately conservative (sqrt(2) for identity) and shifts sampled edges.
    private static float RasterScale(Matrix3x2 transform)
    {
        double a = ((double)transform.M11 * transform.M11) + ((double)transform.M12 * transform.M12);
        double b = ((double)transform.M11 * transform.M21) + ((double)transform.M12 * transform.M22);
        double c = ((double)transform.M21 * transform.M21) + ((double)transform.M22 * transform.M22);
        return (float)Math.Min(float.MaxValue, Math.Sqrt((a + c + Math.Sqrt(((a - c) * (a - c)) + (4 * b * b))) / 2));
    }

    private async Task PrepareAsync(Request request, IGraphicDevice device, DrawingTarget2D target)
    {
        DrawingSceneEntry2D entry = request.Entry;
        bool placed = entry.LocalGeometryBounds is { Width: > 0, Height: > 0 } && entry.ViewportBounds is not null;

        // Non-viewport commands bake the scratch tile offset into the prepared geometry.
        float requestedScale = RasterScale(entry.Transform * Matrix3x2.CreateScale(target.PixelScale));
        if (_nodes.TryGetValue(entry.Node, out Asset? existing) && existing.Content == entry.ContentRevision && existing.Clip == entry.GeometryClip
            && existing.Placed == placed && existing.ClipRule == entry.GeometryClipRule && existing.LocalBounds == entry.LocalGeometryBounds && existing.LocalTransform == entry.LocalGeometryTransform
            && existing.PixelScale == target.PixelScale && (!placed || requestedScale <= existing.PreparedScale)
            && (placed || (existing.Property == entry.PropertyRevision && existing.Origin == target.PixelOrigin)))
        {
            request.Asset = existing;
            return;
        }

        Remove(entry.Node);
        var info = new DrawingTargetInfo2D { Description = _description!, PixelScale = 1, LoadOp = AttachmentLoadOp.Load };
        if (_sharedFill is null)
        {
            _sharedFill = new(device, info, FillMethod2D.GpuScanline, tiling: _tiling);
            _sharedStroke = new(device, info, StrokeRenderingMethod2D.GpuPatches, prepareSceneCoverage: _coverageCacheLimit > 0);
            _sharedBudget = _owner.ReserveRecording(_sharedFill.ScratchBytes + _sharedStroke.ResidentBytes + 4096);
            _strokeScratchBytes = _sharedStroke.ResidentBytes;
        }

        Matrix3x2 pixels = Matrix3x2.CreateScale(target.PixelScale) * Matrix3x2.CreateTranslation(-target.PixelOrigin);
        Matrix3x2 transform = entry.Transform * pixels;
        IReadOnlyList<DrawingSceneClip2D> clips = entry.Clips;
        Matrix3x2 inverse = Matrix3x2.Identity;
        if (placed)
        {
            Rect2D bounds = entry.LocalGeometryBounds!.Value;
            Matrix3x2 local = entry.LocalGeometryTransform ?? Matrix3x2.Identity;
            Vector2 minimum = new(float.PositiveInfinity), maximum = new(float.NegativeInfinity);
            foreach (Vector2 corner in new[] { new Vector2(bounds.X, bounds.Y), new Vector2(bounds.X + bounds.Width, bounds.Y), new Vector2(bounds.X, bounds.Y + bounds.Height), new Vector2(bounds.X + bounds.Width, bounds.Y + bounds.Height) })
            {
                var point = Vector2.Transform(corner, local);
                minimum = Vector2.Min(minimum, point);
                maximum = Vector2.Max(maximum, point);
            }

            bounds = new(minimum.X, minimum.Y, maximum.X - minimum.X, maximum.Y - minimum.Y);
            float scale = Math.Min(RasterScale(transform), Math.Min(target.Description.Width / bounds.Width, target.Description.Height / bounds.Height));
            transform = local * Matrix3x2.CreateTranslation(-bounds.X, -bounds.Y) * Matrix3x2.CreateScale(scale);
            if (!Matrix3x2.Invert(transform, out inverse))
            {
                throw new NotSupportedException("The scanline local placement is singular.");
            }

            clips = entry.GeometryClip is { } clip ? [new(clip, entry.GeometryClipRule, transform)] : [];
        }
        else
        {
            clips = entry.Clips.Select(clip => clip with { Transform = clip.Transform * pixels }).ToArray();
        }

        DrawList2D source = Renderer2D.TransformPages([entry.Content], transform, clips);
        var renderer = new FillMethodRenderer2D(device, info, FillMethod2D.GpuScanline, shared: _sharedFill, sharedStroke: _sharedStroke, tiling: _tiling);
        try
        {
            await renderer.PrepareSceneAsync(source).ConfigureAwait(false);
            long growth = _sharedStroke!.ResidentBytes - _strokeScratchBytes;
            if (growth > 0)
            {
                _sharedGrowth.Add(_owner.ReserveRecording(growth));
                _strokeScratchBytes += growth;
            }

            long bytes = renderer.ProgressiveResidentBytes + renderer.ProgressiveCpuBytes + 512;
            IDisposable budget;
            while (true)
            {
                try
                {
                    budget = _owner.ReserveRecording(bytes);
                    break;
                }
                catch (InvalidOperationException failure) when (GraphicsResidentBudget.IsExceeded(failure) && _nodes.Keys.FirstOrDefault(node => !_visible.Contains(node)) is var victim && victim != default)
                {
                    Remove(victim);
                }
            }

            try
            {
                var asset = new Asset(renderer, budget, entry.ContentRevision, entry.PropertyRevision, entry.GeometryClip, entry.GeometryClipRule, entry.LocalGeometryBounds, entry.LocalGeometryTransform, placed, inverse, requestedScale, target.PixelScale, target.PixelOrigin);
                _nodes.Add(entry.Node, asset);
                request.Asset = asset;
            }
            catch
            {
                budget.Dispose();
                throw;
            }
        }
        catch
        {
            renderer.Dispose();
            throw;
        }
    }

    private void PrepareCoverage(Asset asset)
    {
        if (_coverageCacheBytes >= _coverageCacheLimit || asset.CoverageBudget is not null)
        {
            return;
        }

        IDisposable? budget = TryReserveCoverage(asset.Renderer.CoverageCacheBudgetBytes);
        if (budget is null)
        {
            asset.Renderer.DiscardCoveragePlans();
            return;
        }

        try
        {
            asset.Renderer.EnableCoverageCache();
            asset.CoverageBudget = budget;
        }
        catch
        {
            budget.Dispose();
            throw;
        }
    }

    private bool ReleaseCoverageAssets()
    {
        bool waves = ClearCoverageWaves();
        DrawingNodeId2D[] nodes = _nodes.Where(pair => pair.Value.CoverageBudget is not null || pair.Value.Renderer.StrokeBatches.Any(batch => batch.CachedStrokeBytes != 0)).Select(pair => pair.Key).ToArray();
        foreach (DrawingNodeId2D node in nodes)
        {
            // CPU metadata and GPU coverage always leave together. The current
            // unpublished admission will rebuild references before recording.
            Remove(node);
        }

        return waves || nodes.Length != 0;
    }

    private IDisposable? TryReserveCoverage(long bytes)
    {
        if (bytes == 0 || bytes > _coverageCacheLimit - _coverageCacheBytes)
        {
            return null;
        }

        IDisposable budget;
        try
        {
            budget = _owner.ReserveRecording(bytes);
        }
        catch (InvalidOperationException failure) when (GraphicsResidentBudget.IsExceeded(failure))
        {
            // A rejected optional reservation keeps the existing scratch path.
            return null;
        }

        _coverageCacheBytes += bytes;
        return new CoverageReservation(this, budget, bytes);
    }

    private async ValueTask PrepareCoverageWavesAsync(Admission admission, IReadOnlyList<Request> live, IGraphicDevice device, CancellationToken token)
    {
        int capacity = FillMethodRenderer2D.CoverageWave.MaximumCapacity(device);
        if (capacity < 2 || _coverageWavesUnsupported)
        {
            return;
        }

        FillMethodRenderer2D.CoverageWork[] work = live.Select(request => request.Asset!.Renderer).Distinct().SelectMany(renderer => renderer.PendingCoverageWork()).ToArray();
        for (int first = 0, slot = 0; first + 1 < work.Length && slot < 32; first += capacity, slot++)
        {
            if (slot == _coverageWaves.Count)
            {
                long bytes = FillMethodRenderer2D.CoverageWave.BudgetBytes(capacity);
                IDisposable? budget = TryReserveCoverage(bytes);
                if (budget is null)
                {
                    break;
                }

                try
                {
                    _coverageWaves.Add(new(_sharedFill!.CreateCoverageWave(capacity), budget, bytes));
                }
                catch (NotSupportedException)
                {
                    budget.Dispose();
                    _coverageWavesUnsupported = true;
                    break;
                }
                catch
                {
                    budget.Dispose();
                    throw;
                }
            }

            FillMethodRenderer2D.CoverageWave wave = _coverageWaves[slot].Wave;
            if (await wave.PrepareAsync(work.AsSpan(first, Math.Min(capacity, work.Length - first)).ToArray(), token).ConfigureAwait(false))
            {
                admission.Waves.Add(wave);
                admission.SharedBatches += wave.WorkCount;
                admission.SharedDispatches += wave.DispatchCount;
                admission.SharedPacketUploadBytes += wave.PacketUploadBytes;
            }
        }
    }

    private bool ClearCoverageWaves()
    {
        bool hadWaves = _coverageWaves.Count != 0;
        foreach (CoverageWaveOwner wave in _coverageWaves)
        {
            wave.Wave.Dispose();
            wave.Budget.Dispose();
        }

        _coverageWaves.Clear();
        return hadWaves;
    }

    private void WriteCoverageDiagnostics(Admission admission)
    {
        string? path = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_CACHE_DIAGNOSTICS");
        if (path is null)
        {
            return;
        }

        AppendDiagnostic(path, admission, (writer, values) =>
        {
            writer.WriteNumber("cacheHits", values.Requests.Sum(request => request.CacheHits));
            writer.WriteNumber("computeBatches", values.Requests.Sum(request => request.ComputeBatches));
            writer.WriteNumber("dispatches", values.Requests.Sum(request => request.Dispatches));
            writer.WriteNumber("retainedBytes", _coverageCacheBytes);
            writer.WriteNumber("maskBytes", _nodes.Values.Sum(asset => asset.Renderer.CachedCoverageBytes));
            writer.WriteNumber("reservedStrokeBytes", _nodes.Values.Sum(asset => asset.Renderer.StrokeBatches.Sum(batch => batch.ReservedStrokeBytes)));
            writer.WriteNumber("cachedStrokeBytes", _nodes.Values.Sum(asset => asset.Renderer.StrokeBatches.Sum(batch => batch.CachedStrokeBytes)));
            writer.WriteNumber("requestedStrokeBytes", _nodes.Values.Sum(asset => asset.Renderer.StrokeBatches.Sum(batch => batch.RequestedStrokeBytes)));
            writer.WriteNumber("strokeMaskHits", values.Requests.Where(request => request.Recorded).Sum(request => request.Asset!.Renderer.StrokeBatches.Sum(batch => batch.StrokeMaskHits)));
            writer.WriteNumber("strokeMaskPasses", values.Requests.Where(request => request.Recorded).Sum(request => request.Asset!.Renderer.StrokeBatches.Sum(batch => batch.StrokeMaskPasses)));
            writer.WriteNumber("densePackedBytes", _nodes.Values.Sum(asset => asset.Renderer.DenseCoverageBytes));
            writer.WriteNumber("emptyTiles", _nodes.Values.Sum(asset => asset.Renderer.CoverageEmptyTiles));
            writer.WriteNumber("fullTiles", _nodes.Values.Sum(asset => asset.Renderer.CoverageFullTiles));
            writer.WriteNumber("edgeTiles", _nodes.Values.Sum(asset => asset.Renderer.CoverageEdgeTiles));
            writer.WriteNumber("denseShapes", _nodes.Values.Sum(asset => asset.Renderer.CoverageDenseShapes));
            writer.WriteNumber("planningMilliseconds", values.Requests.Sum(request => request.CoveragePlanningMilliseconds));
            writer.WriteNumber("cachedBatches", _nodes.Values.Sum(asset => asset.Renderer.CachedCoverageBatches));
            writer.WriteNumber("retainedAssets", _nodes.Count);
            writer.WriteNumber("limitBytes", _coverageCacheLimit);
            writer.WriteNumber("admissionRetries", values.Retries);
            writer.WriteNumber("sharedDispatches", values.SharedDispatches);
            writer.WriteNumber("sharedBatches", values.SharedBatches);
            writer.WriteNumber("sharedPacketUploadBytes", values.SharedPacketUploadBytes);
            writer.WriteNumber("wavePoolBytes", _coverageWaves.Sum(wave => wave.Bytes));
            writer.WriteNumber("wavePoolCount", _coverageWaves.Count);
        });
    }

    private void Remove(DrawingNodeId2D node)
    {
        if (_nodes.Remove(node, out Asset? asset))
        {
            asset.Dispose();
        }
    }

    private void ClearSharedGrowth()
    {
        foreach (IDisposable budget in _sharedGrowth)
        {
            budget.Dispose();
        }

        _sharedGrowth.Clear();
        _strokeScratchBytes = 0;
    }

    private readonly record struct RequestDiagnostic(DrawingNodeId2D Node, bool Reused, bool Viewport, int Commands, double Milliseconds);

    private sealed class CoverageReservation(DrawingScanlineSceneState state, IDisposable budget, long bytes) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                state._coverageCacheBytes -= bytes;
                budget.Dispose();
            }
        }
    }

    private sealed record CoverageWaveOwner(FillMethodRenderer2D.CoverageWave Wave, IDisposable Budget, long Bytes);

    private sealed record Asset(FillMethodRenderer2D Renderer, IDisposable Budget, ulong Content, ulong Property, Path2D? Clip, FillRule2D ClipRule, Rect2D? LocalBounds, Matrix3x2? LocalTransform, bool Placed, Matrix3x2 Inverse, float PreparedScale, float PixelScale, Vector2 Origin) : IDisposable
    {
        internal IDisposable? CoverageBudget { get; set; }

        internal bool StrokeCoverageChecked { get; set; }

        public void Dispose()
        {
            Renderer.Dispose();
            CoverageBudget?.Dispose();
            Budget.Dispose();
        }
    }

    private sealed class Request(DrawingSceneEntry2D entry)
    {
        internal DrawingSceneEntry2D Entry { get; } = entry;

        internal GraphicsPipelinePass? Pass { get; set; }

        internal Asset? Asset { get; set; }

        internal bool Recorded { get; set; }

        internal int CacheHits { get; set; }

        internal int ComputeBatches { get; set; }

        internal int Dispatches { get; set; }

        internal double CoveragePlanningMilliseconds { get; set; }
    }

    private sealed class Admission(DrawingScanlineSceneState state, IGraphicDevice device, DrawingTarget2D target, GraphicsPipelineBuilder builder) : IGraphicsPipelineAsyncPreparation
    {
        public bool RequiresAsyncPreparation => true;

        internal WeakReference<GraphicsPipelineBuilder> Builder { get; } = new(builder);

        internal List<Request> Requests { get; } = [];

        internal List<FillMethodRenderer2D.CoverageWave> Waves { get; } = [];

        internal GraphicsPipelinePass? CoveragePass { get; set; }

        internal int SharedDispatches { get; set; }

        internal int SharedBatches { get; set; }

        internal long SharedPacketUploadBytes { get; set; }

        internal bool Completed { get; set; }

        internal int Retries { get; private set; }

        public void Validate()
        {
        }

        public void Prepare(GraphicsPipelinePreparationContext context) => throw new InvalidOperationException("GPU scanline preparation requires asynchronous execution.");

        public async ValueTask PrepareAsync(GraphicsPipelinePreparationContext context, CancellationToken cancellationToken)
        {
            string? diagnosticPath = Environment.GetEnvironmentVariable("LUMYTE_SCANLINE_PREP_DIAGNOSTICS");
            List<RequestDiagnostic>? diagnostics = diagnosticPath is null ? null : [];
            Request[] live = Requests.Where(request => context.LivePasses.Contains(request.Pass!)).ToArray();
            bool cacheAllowed = true;
            while (true)
            {
                try
                {
                    // Mandatory content for every visible request is reserved
                    // before this admission consumes any optional cache space.
                    foreach (Request request in live)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        Asset? previous = diagnostics is null ? null : state._nodes.GetValueOrDefault(request.Entry.Node);
                        long started = diagnostics is null ? 0 : Stopwatch.GetTimestamp();
                        await state.PrepareAsync(request, device, target).ConfigureAwait(false);
                        diagnostics?.Add(new(request.Entry.Node, ReferenceEquals(previous, request.Asset), request.Entry.ViewportBounds is not null, request.Entry.Content.Count, Stopwatch.GetElapsedTime(started).TotalMilliseconds));
                    }

                    break;
                }
                catch (InvalidOperationException failure) when (cacheAllowed && GraphicsResidentBudget.IsExceeded(failure) && state.ReleaseCoverageAssets())
                {
                    // Previous-frame optional masks may occupy space needed by
                    // new visible content. Nothing has been recorded yet, so
                    // discard whole cached assets and re-admit without masks.
                    cacheAllowed = false;
                    Retries++;
                    diagnostics?.Clear();
                    foreach (Request request in live)
                    {
                        request.Asset = null;
                    }
                }
            }

            if (cacheAllowed)
            {
                foreach (Request request in live)
                {
                    double before = request.Asset!.Renderer.CoveragePlanningMilliseconds;
                    state.PrepareCoverage(request.Asset);
                    request.CoveragePlanningMilliseconds = request.Asset.Renderer.CoveragePlanningMilliseconds - before;
                }
            }

            if (cacheAllowed)
            {
                await state.PrepareCoverageWavesAsync(this, live, device, cancellationToken).ConfigureAwait(false);

                // Fill masks and shared dispatch storage take priority. Spend the
                // remaining budget on small pages to avoid repeated scratch clears.
                if (state._coverageCacheLimit > state._coverageCacheBytes)
                {
                    List<StrokeMethodRenderer2D>? strokes = null;
                    foreach (Request request in live)
                    {
                        Asset asset = request.Asset!;
                        if (!asset.StrokeCoverageChecked && asset.Renderer.StrokeBatches.Count != 0)
                        {
                            (strokes ??= []).AddRange(asset.Renderer.StrokeBatches);
                            asset.StrokeCoverageChecked = true;
                        }
                    }

                    if (strokes is not null)
                    {
                        foreach (StrokeMethodRenderer2D stroke in strokes.OrderBy(stroke => stroke.RequestedStrokeBytes))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            stroke.EnableSceneCoverage(state.TryReserveCoverage);
                        }
                    }
                }
            }

            if (diagnostics is not null)
            {
                AppendDiagnostic(diagnosticPath!, diagnostics, static (writer, requests) =>
                {
                    writer.WriteStartArray("requests");
                    foreach (RequestDiagnostic request in requests)
                    {
                        writer.WriteStartObject();
                        writer.WriteString("node", request.Node.ToString());
                        writer.WriteBoolean("reused", request.Reused);
                        writer.WriteBoolean("viewport", request.Viewport);
                        writer.WriteNumber("commands", request.Commands);
                        writer.WriteNumber("milliseconds", request.Milliseconds);
                        writer.WriteEndObject();
                    }

                    writer.WriteEndArray();
                });
            }
        }

        public void Dispose()
        {
            if (!Completed)
            {
                state.ClearCoverageWaves();
                foreach (Request request in Requests.Where(request => request.Asset is not null))
                {
                    state.Remove(request.Entry.Node);
                }
            }
        }

        internal void RecordCoverage(IGraphicsCommandBuffer commands)
        {
            foreach (FillMethodRenderer2D renderer in Requests.Where(request => request.Asset is not null).Select(request => request.Asset!.Renderer).Distinct())
            {
                renderer.ResetCoverageStatistics();
            }

            foreach (FillMethodRenderer2D.CoverageWave wave in Waves)
            {
                wave.Record(commands);
            }
        }
    }
}
