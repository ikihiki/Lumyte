using System.Diagnostics;
using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

// Scanline and comparison paths resolve fills in painter order;
// intervening strokes use the existing optimized GPU-patch backend.
internal sealed partial class FillMethodRenderer2D : IDisposable
{
    private readonly IGraphicDevice _device;
    private readonly StrokeMethodRenderer2D? _sharedStroke;
    private readonly CoverageState _coverageState;
    private readonly DrawingTargetInfo2D _target;
    private readonly FillMethod2D _method;
    private readonly bool _batchScanline;
    private readonly int _rowLimit;
    private readonly bool _retainRowPlans;
    private readonly bool _retainStrokePlacements;
    private readonly ScanlineGeometryCache2D? _scanlineGeometry;
    private readonly StrokeShapeCache2D? _strokeGeometryCache;
    private readonly HashSet<(Path2D Path, Matrix3x2 Linear)> _activeGeometry = [];
    private readonly bool _retainCpuPreparation;
    private readonly List<IDisposable> _owned = [];
    private readonly List<StrokeMethodRenderer2D> _common = [];
    private readonly IGraphicsPipeline? _strips;
    private readonly IGraphicsPipeline? _fan;
    private readonly IGraphicsPipeline? _resolve;
    private readonly IGraphicsComputePipeline? _compute;
    private readonly DrawingCaptureTarget2D _capture;
    private readonly IGraphicsTexture? _mask;
    private readonly IGraphicsTextureView? _maskView;
    private readonly IGraphicsTexture? _depth;
    private readonly IGraphicsTextureView? _depthView;
    private readonly IGraphicsSampler? _sampler;
    private readonly IGraphicsBuffer<uint>? _coverage;
    private readonly uint _atlasSize;
    private readonly List<Part> _parts = [];
    private readonly List<ScanlineBatch> _scanlineBatches = [];
    private readonly List<Vector4> _frameData = [];
    private readonly List<DrawingCommandPlacement2D> _pendingPlacements = [];
    private readonly List<uint> _rowScratch = [];
    private readonly List<Vector4>[] _rowBuckets = Enumerable.Range(0, 12).Select(_ => new List<Vector4>()).ToArray();
    private readonly List<Vector4>[] _rowRanges = Enumerable.Range(0, 12).Select(_ => new List<Vector4>()).ToArray();
    private int _strokePlacementHits;
    private int _strokeUncachedBuilds;
    private int _strokeUncachedRegions;
    private DrawList2D? _source;
    private IGraphicsBuffer<Vector4>? _upload;
    private IGraphicsBuffer<Vector4>? _data;
    private ArgumentTablePlan? _plan;
    private ShaderResources? _rasterResources;
    private ShaderResources? _resolveResources;
    private ShaderResources? _computeResources;
    private IGpuRef<Vector4>? _rasterRef;
    private IGpuRef<Vector4>? _resolveRef;
    private IGpuRef<Vector4>? _computeRef;
    private IGpuRef<uint>? _coverageReadRef;
    private IGpuRef<uint>? _coverageWriteRef;
    private IGpuRef<IGraphicsTextureView>? _maskRef;
    private IGpuRef<IGraphicsSampler>? _samplerRef;
    private IGraphicsBuffer<Vector4>? _geometryData;
    private IGraphicsBuffer<Vector4>? _geometryUpload;
    private IGpuRef<Vector4>? _geometryRef;
    private int _geometryUploaded;
    private int _geometryCopyFirst;
    private int _geometryCopyCount;
    private double _geometryMilliseconds;
    private double _candidatesMilliseconds;
    private double _commonMilliseconds;
    private double _buffersMilliseconds;
    private StrokePreparationProfile2D _commonPreparation = new(0, 0, 0, 0, 0, false);
    private bool _geometryUsed;
    private bool _outputUsed;
    private IGraphicsTextureView? _frameOutputView;
    private bool _maskUsed;
    private DrawingPreparationBudget2D? _preparationBudget;
    private Matrix3x2 _presentation = Matrix3x2.Identity;
    private ScissorRect? _presentationClip;
    private int _dataCount;
    private bool _dataPending = true;

    internal FillMethodRenderer2D(IGraphicDevice device, DrawingTargetInfo2D target, FillMethod2D method, bool batchScanline = true, bool retainScanline = true, bool retainRowPlans = false, bool retainStrokePlacements = true, bool retainCpuPreparation = true, FillMethodRenderer2D? shared = null, StrokeMethodRenderer2D? sharedStroke = null, DrawingTilingOptions2D? tiling = null)
    {
        if (target.Description.Width > 2048 || target.Description.Height > 2048)
        {
            throw new NotSupportedException("Fill comparison is bounded to 2048 physical pixels per axis.");
        }

        tiling?.Validate();
        _tiling = tiling;
        (_device, _target, _method) = (device, target, method);
        _batchScanline = batchScanline;
        _rowLimit = retainScanline ? 2048 : 1024;
        _retainCpuPreparation = retainCpuPreparation;
        _strokeGeometryCache = retainCpuPreparation ? new StrokeShapeCache2D() : null;
        _retainRowPlans = retainRowPlans;
        _retainStrokePlacements = retainStrokePlacements;
        _scanlineGeometry = method == FillMethod2D.GpuScanline && retainScanline ? new(incremental: retainCpuPreparation) : null;
        _coverageState = shared?._coverageState ?? new();
        _sharedStroke = sharedStroke;
        if (shared is not null)
        {
            if (method != FillMethod2D.GpuScanline || shared._method != method || shared._target != target)
            {
                throw new ArgumentException("Shared scanline resources require the same method and target.", nameof(shared));
            }

            _strips = shared._strips;
            _capture = shared._capture;
            _resolve = shared._resolve;
            _compute = shared._compute;
            _coverage = shared._coverage;
            return;
        }

        try
        {
            if (method is FillMethod2D.CpuScanline or FillMethod2D.StencilCover)
            {
                _strips = Pipeline("stroke-strips-vertex", "stroke-strips-fragment");
            }

            _capture = Own(new DrawingCaptureTarget2D(device, target.Description));
            if (method == FillMethod2D.StencilCover)
            {
                _fan = Pipeline("fill-fan", "stroke-white-fragment");
                _resolve = Pipeline("stroke-resolve-vertex", "stroke-resolve-fragment");
                _atlasSize = Math.Max(target.Description.Width, target.Description.Height) * 4;
                _mask = Own(device.CreateTexture(new() { Width = _atlasSize, Height = _atlasSize, Format = TextureFormat.R8Unorm, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled }));
                _maskView = Own(_mask.CreateView());
                _depth = Own(device.CreateTexture(new() { Width = _atlasSize, Height = _atlasSize, Format = TextureFormat.Depth24Stencil8, Usage = TextureUsage.RenderAttachment }));
                _depthView = Own(_depth.CreateView());
                _sampler = Own(device.CreateSampler(new() { MinFilter = FilterMode.Nearest, MagFilter = FilterMode.Nearest }));
            }
            else if (method != FillMethod2D.CpuScanline)
            {
                _resolve = Pipeline("stroke-compute-resolve-vertex", "stroke-compute-resolve-fragment");
                IGraphicsShader shader = Shader(method != FillMethod2D.GpuScanline ? "fill-edge-compute"
                    : retainScanline ? "fill-scanline-compute" : "fill-scanline-compact-compute");
                _compute = Own(device.CreateComputePipeline(new() { ComputeShader = shader }));
                _coverage = Own(device.CreateBuffer<uint>(new() { Count = 2048 * (ulong)(method == FillMethod2D.GpuScanline ? 2048 : target.Description.Height), Usage = BufferUsage.ShaderRead | BufferUsage.ShaderWrite, Memory = MemoryPreference.Automatic }));
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal long UploadBytes { get; private set; }

    internal long ProgressiveResidentBytes => DataBytes + _common.Sum(common => common.ResidentBytes);

    internal long ProgressiveCpuBytes => TilePlanBudgetBytes + 512L + (_frameData.Capacity * 16L) + (_pendingPlacements.Capacity * 64L)
        + (_rowScratch.Capacity * 4L) + (_rowBuckets.Sum(bucket => (long)bucket.Capacity) * 16)
        + (_rowRanges.Sum(bucket => (long)bucket.Capacity) * 16) + (_parts.Capacity * 128L)
        + (_scanlineGeometry?.Bytes ?? 0) + ((_scanlineGeometry?.Data.Capacity ?? 0) * 16L)
        + (_strokeGeometryCache?.Bytes ?? 0) + _common.Sum(common => common.PreparedCpuBytes);

    internal long PendingUploadBytes => (_dataPending ? _dataCount * 16L : 0) + (_geometryCopyCount * 16L) + _common.Sum(common => common.PendingUploadBytes);

    internal long DataBytes => (long)(_data?.SizeInBytes ?? 0) + (long)(_upload?.SizeInBytes ?? 0) + (long)(_geometryData?.SizeInBytes ?? 0) + (long)(_geometryUpload?.SizeInBytes ?? 0);

    internal long ScratchBytes => _method == FillMethod2D.StencilCover ? (long)_atlasSize * _atlasSize * 5 : (long)(_coverage?.SizeInBytes ?? 0);

    internal IReadOnlyList<StrokeMethodRenderer2D> StrokeBatches => _common;

    internal int Candidates { get; private set; }

    internal int GeometryCount { get; private set; }

    internal IGraphicsTexture ProgressiveOutput => _capture.Output;

    internal IGraphicsTextureView ProgressiveOutputView => _capture.View;

    internal IGraphicsBuffer<byte> ProgressiveReadback => _capture.Readback;

    internal uint ProgressivePitch => _capture.Pitch;

    public void Dispose()
    {
        ClearData();
        _strokeGeometryCache?.Clear();
        _geometryData?.Dispose();
        _geometryUpload?.Dispose();
        foreach (StrokeMethodRenderer2D common in _common)
        {
            common.Dispose();
        }

        for (int index = _owned.Count - 1; index >= 0; index--)
        {
            _owned[index].Dispose();
        }
    }

    internal Task<FillMethodFrame2D> RenderAsync(DrawList2D source, bool capturePixels = true)
        => RenderCoreAsync(source, capturePixels, null, new(0, 0, 0, 1));

    internal async Task<FillMethodFrame2D> RenderToTargetAsync(DrawList2D source, IGraphicsTextureView view, TextureBarrierDesc attachmentBarrier, Vector4 clearColor)
    {
        if (view.Texture.Width != _target.Description.Width || view.Texture.Height != _target.Description.Height || view.Texture.Format != _target.Description.Format
            || !ReferenceEquals(view.Texture, attachmentBarrier.Texture))
        {
            throw new ArgumentException("The borrowed target must match the renderer description and barrier.", nameof(view));
        }

        _frameOutputView = view;
        try
        {
            return await RenderCoreAsync(source, false, attachmentBarrier, clearColor).ConfigureAwait(false);
        }
        finally
        {
            _frameOutputView = null;
        }
    }

    internal async Task PrepareSceneAsync(DrawList2D source)
    {
        _geometryCopyCount = 0;
        await PrepareAsync(source).ConfigureAwait(false);
        _source = source;
    }

    internal void CompleteSceneFrame()
    {
        CompleteCoverageCache();
        foreach (StrokeMethodRenderer2D common in _common)
        {
            common.CompleteSceneFrame();
        }
    }

    internal async Task PrepareIncrementalAsync(DrawList2D source, DrawingPreparationBudget2D budget)
    {
        _preparationBudget = budget;
        _geometryCopyCount = 0;
        try
        {
            await PrepareAsync(source).ConfigureAwait(false);
            _source = source;
        }
        finally
        {
            _preparationBudget = null;
        }
    }

    internal async Task RecordPreparedAsync(IGraphicsCommandBuffer commands, IGraphicsTextureView view, Matrix3x2 presentation, ScissorRect? clip = null)
    {
        if (!ReferenceEquals(_coverageWaveCommands, commands))
        {
            ResetCoverageStatistics();
        }

        if (clip is { Width: 0 } or { Height: 0 })
        {
            // A skipped retry must not publish masks from a discarded command buffer.
            if (!ReferenceEquals(_coverageCommands, commands))
            {
                _coverageCommands = null;
            }

            return;
        }

        _presentationClip = clip;
        _frameOutputView = view;
        _presentation = presentation;
        RecordPreparedUploads(commands);

        await RecordPartsAsync(commands, view).ConfigureAwait(false);
    }

    internal void RecordScanlines(IGraphicsCommandBuffer commands, IGraphicsTextureView view)
    {
        _presentation = Matrix3x2.Identity;
        _frameOutputView = view;
        try
        {
            RecordPreparedUploads(commands);
            foreach (ScanlineBatch batch in _scanlineBatches)
            {
                RecordScanlineBatch(commands, batch);
            }
        }
        finally
        {
            _frameOutputView = null;
        }
    }

    internal void ResetCoverageStatistics() => CoverageCacheHits = CoverageComputeBatches = CoverageDispatches = 0;

    internal void CompletePreparedFrame(IGraphicsSubmission submission)
    {
        if (_coverageCommands is not null && submission.Status == SubmissionStatus.Completed)
        {
            CompleteCoverageCache();
        }

        foreach (StrokeMethodRenderer2D common in _common)
        {
            common.CompleteFrame(submission);
        }
    }

    private static Vector4 Bits(uint a, uint b, uint c, uint d) => new(BitConverter.UInt32BitsToSingle(a), BitConverter.UInt32BitsToSingle(b), BitConverter.UInt32BitsToSingle(c), BitConverter.UInt32BitsToSingle(d));

    private static void Align(List<Vector4> data, int alignment)
    {
        while (data.Count % alignment != 0)
        {
            data.Add(default);
        }
    }

    private static void SetState(IRenderEncoder render, IGraphicsPipeline pipeline, uint width, uint height, bool blend, DepthStencilStateDesc? depth = null, bool write = true)
    {
        render.SetPipeline(pipeline);
        render.SetRenderState(new()
        {
            Rasterization = new() { Cull = CullMode.None },
            DepthStencil = depth ?? new(),
            ColorTargets = [new() { WriteMask = write ? ColorWriteMask.All : 0, BlendEnable = blend, Color = new() { Source = BlendFactor.One, Destination = BlendFactor.OneMinusSourceAlpha }, Alpha = new() { Source = BlendFactor.One, Destination = BlendFactor.OneMinusSourceAlpha } }],
        });
        render.SetViewport(new(0, 0, width, height, 0, 1));
        render.SetScissor(new(0, 0, width, height));
        render.SetStencilReference(0);
        render.SetBlendConstant(new(0, 0, 0, 0));
    }

    private async Task<FillMethodFrame2D> RenderCoreAsync(DrawList2D source, bool capturePixels, TextureBarrierDesc? attachmentBarrier, Vector4 clearColor)
    {
        long started = Stopwatch.GetTimestamp();
        UploadBytes = 0;
        if (_coverageUploads is null || !ReferenceEquals(source, _source))
        {
            _geometryCopyCount = 0;
        }

        _geometryMilliseconds = _candidatesMilliseconds = _commonMilliseconds = _buffersMilliseconds = 0;
        _commonPreparation = new(0, 0, 0, 0, 0, false);
        _strokePlacementHits = 0;
        bool changed = !ReferenceEquals(source, _source) || _method == FillMethod2D.CpuScanline;
        if (changed)
        {
            try
            {
                await PrepareAsync(source).ConfigureAwait(false);
            }
            catch
            {
                _source = null;
                throw;
            }
        }

        double prepare = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        long recording = Stopwatch.GetTimestamp();
        using IGraphicsCommandBuffer commands = _device.CreateCommandBuffer(new());
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite);
        var copy = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        commands.Barrier(attachmentBarrier ?? new TextureBarrierDesc { Texture = _capture.Output, Range = new(0, 1, 0, 1), BeforeState = _outputUsed ? TextureState.CopySource : TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = _outputUsed ? copy : default, After = color });
        if (_coverageUploads is not null)
        {
            RecordPreparedUploads(commands);
        }
        else if (_geometryCopyCount != 0)
        {
            var geometryRead = new BarrierScope(PipelineStage.ComputeShader, ResourceAccess.ShaderRead);
            var geometryWrite = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
            commands.Barrier(new BufferBarrierDesc<Vector4> { Buffer = _geometryData!.SliceElements(0, _geometryData.Count), Before = _geometryUsed ? geometryRead : default, After = geometryWrite });
            commands.CopyBuffer(_geometryUpload!.SliceElements((ulong)_geometryCopyFirst, (ulong)_geometryCopyCount), _geometryData.SliceElements((ulong)_geometryCopyFirst, (ulong)_geometryCopyCount));
            commands.Barrier(new BufferBarrierDesc<Vector4> { Buffer = _geometryData.SliceElements(0, _geometryData.Count), Before = geometryWrite, After = geometryRead });
            _geometryUploaded = _scanlineGeometry!.Data.Count;
            _geometryUsed = true;
        }

        if (changed)
        {
            commands.CopyBuffer(_upload!.SliceElements(0, (ulong)_dataCount), _data!.SliceElements(0, (ulong)_dataCount));
            commands.Barrier(new BufferBarrierDesc<Vector4> { Buffer = _data.SliceElements(0, _data.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead) });
        }

        IGraphicsTextureView outputView = _frameOutputView ?? _capture.View;
        IRenderEncoder clear = commands.BeginRenderPass(new() { Label = "drawing2d.fill-resolve", ColorAttachments = [new() { View = outputView, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(clearColor.X, clearColor.Y, clearColor.Z, clearColor.W) }] });
        clear.End();
        await RecordPartsAsync(commands, outputView).ConfigureAwait(false);

        if (attachmentBarrier is null)
        {
            commands.Barrier(new TextureBarrierDesc { Texture = _capture.Output, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = color, After = copy });
        }

        if (capturePixels)
        {
            commands.CopyTextureToBuffer(new() { Texture = _capture.Output, Width = _target.Description.Width, Height = _target.Description.Height }, new() { Buffer = _capture.Readback.SliceElements(0, _capture.Readback.Count), BytesPerRow = _capture.Pitch, RowsPerImage = _target.Description.Height });
        }

        commands.Finish();
        double record = Stopwatch.GetElapsedTime(recording).TotalMilliseconds;
        long submitting = Stopwatch.GetTimestamp();
        double submit;
        using (IGraphicsSubmission submission = _device.Queue.Submit([commands]))
        {
            await submission.WaitAsync().ConfigureAwait(false);
            submit = Stopwatch.GetElapsedTime(submitting).TotalMilliseconds;
            commands.Dispose();
            CompleteCoverageCache();
            foreach (StrokeMethodRenderer2D common in _common)
            {
                common.CompleteFrame(submission);
            }
        }

        _outputUsed |= attachmentBarrier is null;
        double frame = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        byte[] pixels = [];
        if (capturePixels)
        {
            await _capture.Readback.MapAsync().ConfigureAwait(false);
            byte[] padded = new byte[_capture.Readback.Count];
            _capture.Readback.CopyTo(padded);
            _capture.Readback.Unmap();
            pixels = new byte[_target.Description.Width * _target.Description.Height * 4];
            for (int y = 0; y < _target.Description.Height; y++)
            {
                padded.AsSpan((int)(y * _capture.Pitch), (int)_target.Description.Width * 4).CopyTo(pixels.AsSpan(y * (int)_target.Description.Width * 4));
            }
        }

        var preparation = new FillMethodPreparation2D(_geometryMilliseconds, _candidatesMilliseconds, _commonMilliseconds, _buffersMilliseconds, changed ? _scanlineGeometry?.Hits ?? 0 : 0, changed ? _scanlineGeometry?.Builds ?? 0 : 0, _scanlineGeometry?.Bytes ?? 0, _geometryCopyCount * 16L, changed ? _dataCount * 16L : 0, changed ? _scanlineGeometry?.RowHits ?? 0 : 0, changed ? _scanlineGeometry?.RowBuilds ?? 0 : 0, _commonPreparation, changed ? _scanlineGeometry?.PlanHits ?? 0 : 0, changed ? _scanlineGeometry?.PlanBuilds ?? 0 : 0, _strokePlacementHits, changed ? _strokeGeometryCache?.Hits ?? 0 : 0, changed ? (_strokeGeometryCache?.Builds ?? 0) + _strokeUncachedBuilds : 0, changed ? _strokeGeometryCache?.PeakBytes ?? 0 : 0, changed ? _scanlineGeometry?.Evictions ?? 0 : 0, changed ? _scanlineGeometry?.Compactions ?? 0 : 0, changed ? (_strokeGeometryCache?.RegionBuilds ?? 0) + _strokeUncachedRegions : 0);
        return new(pixels, prepare, record, submit, frame, UploadBytes, DataBytes, ScratchBytes, GeometryCount, Candidates, preparation);
    }

    private void RecordPreparedUploads(IGraphicsCommandBuffer commands)
    {
        // Multiple waves may share this recording. Keep all inputs pending until
        // acknowledgment so a replacement command buffer can retry the copies.
        bool pendingCoverage = _coverageUploads is not null;
        if (pendingCoverage && ReferenceEquals(_coverageCommands, commands))
        {
            return;
        }

        if (_geometryCopyCount != 0)
        {
            var read = new BarrierScope(PipelineStage.ComputeShader, ResourceAccess.ShaderRead);
            var write = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
            commands.Barrier(new BufferBarrierDesc<Vector4> { Buffer = _geometryData!.SliceElements(0, _geometryData.Count), Before = _geometryUsed ? read : default, After = write });
            commands.Barrier(new BufferBarrierDesc<Vector4> { Buffer = _geometryUpload!.SliceElements((ulong)_geometryCopyFirst, (ulong)_geometryCopyCount), Before = new(PipelineStage.Host | PipelineStage.Copy, ResourceAccess.HostWrite | ResourceAccess.CopyRead), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
            commands.CopyBuffer(_geometryUpload!.SliceElements((ulong)_geometryCopyFirst, (ulong)_geometryCopyCount), _geometryData.SliceElements((ulong)_geometryCopyFirst, (ulong)_geometryCopyCount));
            commands.Barrier(new BufferBarrierDesc<Vector4> { Buffer = _geometryData.SliceElements(0, _geometryData.Count), Before = write, After = read });
            _geometryUsed = true;
            if (!pendingCoverage)
            {
                _geometryUploaded = _scanlineGeometry!.Data.Count;
                _geometryCopyCount = 0;
            }
        }

        if (_dataPending)
        {
            if (pendingCoverage)
            {
                commands.Barrier(new BufferBarrierDesc<Vector4> { Buffer = _data!.SliceElements(0, _data.Count), Before = new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead), After = new(PipelineStage.Copy, ResourceAccess.CopyWrite) });
            }

            commands.Barrier(new BufferBarrierDesc<Vector4> { Buffer = _upload!.SliceElements(0, (ulong)_dataCount), Before = new(PipelineStage.Host | PipelineStage.Copy, ResourceAccess.HostWrite | ResourceAccess.CopyRead), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
            commands.CopyBuffer(_upload!.SliceElements(0, (ulong)_dataCount), _data!.SliceElements(0, (ulong)_dataCount));
            commands.Barrier(new BufferBarrierDesc<Vector4> { Buffer = _data.SliceElements(0, _data.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead) });
            _dataPending = pendingCoverage;
        }

        if (pendingCoverage)
        {
            _coverageCommands = commands;
        }
    }

    private async Task RecordPartsAsync(IGraphicsCommandBuffer commands, IGraphicsTextureView outputView)
    {
        for (int partIndex = 0; partIndex < _parts.Count; partIndex++)
        {
            Part part = _parts[partIndex];
            if (part.Common >= 0)
            {
                await _common[part.Common].RecordAsync(commands, outputView, presentation: _presentation, presentationClip: _presentationClip).ConfigureAwait(false);
            }
            else if (_method == FillMethod2D.GpuScanline && _batchScanline)
            {
                ScanlineBatch batch = _scanlineBatches.First(batch => batch.First == partIndex);
                RecordScanlineBatch(commands, batch);
                partIndex += batch.Count - 1;
            }
            else if (_method == FillMethod2D.StencilCover)
            {
                RecordStencil(commands, part);
            }
            else if (_method == FillMethod2D.CpuScanline)
            {
                IRenderEncoder render = OutputPass(commands);
                SetState(render, _strips!, _target.Description.Width, _target.Description.Height, true);
                var args = new StrokeStripArguments2D(_rasterRef!, new(_target.Description.Width, _target.Description.Height), 1, (uint)part.First);
                if (part.Count != 0)
                {
                    _rasterResources!.Draw(render, in args, 6, (uint)part.Count);
                }

                render.End();
            }
            else
            {
                RecordCompute(commands, part);
            }
        }
    }

    private async Task PrepareAsync(DrawList2D source)
    {
        ClearCoverageCache();
        _strokeGeometryCache?.BeginFrame();
        _strokeUncachedBuilds = _strokeUncachedRegions = 0;
        Matrix3x2 pixels = Matrix3x2.CreateScale(_target.PixelScale) * Matrix3x2.CreateTranslation(-_target.PixelOrigin);
        int fillCount = 0;
        _activeGeometry.Clear();
        foreach (DrawingCommandPlacement2D placement in source.Placements())
        {
            if (_preparationBudget is not null)
            {
                await _preparationBudget.CheckpointAsync().ConfigureAwait(false);
            }

            if (placement.Command is FillPathCommand2D fill)
            {
                fillCount++;
                if (_retainCpuPreparation && _scanlineGeometry is not null)
                {
                    Matrix3x2 linear = placement.State.Transform * pixels;
                    linear.Translation = Vector2.Zero;
                    _activeGeometry.Add((fill.Path, linear));
                }
            }
        }

        if (_scanlineGeometry?.BeginFrame(_retainCpuPreparation ? _activeGeometry : null) == true)
        {
            _geometryUploaded = 0;
        }

        ResetTilePlan(fillCount);
        _parts.Clear();
        _scanlineBatches.Clear();
        Candidates = GeometryCount = 0;
        List<Vector4> data = _frameData;
        data.Clear();
        System.Runtime.InteropServices.CollectionsMarshal.SetCount(data, checked(fillCount * 7));
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(data).Clear();
        foreach (List<Vector4> bucket in _rowBuckets.Concat(_rowRanges))
        {
            bucket.Clear();
        }

        List<DrawingCommandPlacement2D> pending = _pendingPlacements;
        pending.Clear();
        int shape = 0, common = 0;
        int atlasX = 0, atlasY = 0, shelfHeight = 0, batchFirst = 0;
        var clips = new ClipNormalizationCache2D(_target);
        foreach (DrawingCommandPlacement2D placement in source.Placements())
        {
            if (_preparationBudget is not null)
            {
                await _preparationBudget.CheckpointAsync().ConfigureAwait(false);
            }

            DrawingCommand2D command = placement.Command;
            DrawingState2D fillState = placement.State;
            if (command is not FillPathCommand2D fill)
            {
                pending.Add(placement);
                continue;
            }

            await FlushCommonAsync().ConfigureAwait(false);
            NormalizedClip2D clip = clips.Get(fillState.Clip, pixels, fillState.Clip.Elements);
            if (fill.Paint.Root is not SolidPaintNode2D paint || clip.Kind == NormalizedClipKind2D.SampleMask)
            {
                throw new NotSupportedException("Fill comparison currently requires solid paint and rectangular clips.");
            }

            Vector4 bounds = clip.Kind == NormalizedClipKind2D.None ? new(0, 0, _target.Description.Width, _target.Description.Height) : clip.Samples * 0.25f;
            Vector4 color = DrawingProgram2D.Linear(paint.Color);
            Matrix3x2 transform = fillState.Transform * pixels;
            long geometryStarted = Stopwatch.GetTimestamp();
            ScanlineGeometryCache2D.Entry? retained = _scanlineGeometry?.Get(fill.Path, transform, fillState.Precomputation);
            Vector2 low, high;
            if (retained is not null)
            {
                low = retained.Low + transform.Translation;
                high = retained.High + transform.Translation;
            }
            else
            {
                low = new(float.PositiveInfinity);
                high = new(float.NegativeInfinity);
                foreach (PathSegment2D segment in fill.Path.Segments)
                {
                    int controls = segment.Verb == PathVerb2D.Close ? 0 : segment.Verb == PathVerb2D.Cubic ? 3 : segment.Verb == PathVerb2D.Quadratic ? 2 : 1;
                    for (int index = 0; index < controls; index++)
                    {
                        var point = Vector2.Transform(index == 0 ? segment.P0 : index == 1 ? segment.P1 : segment.P2, transform);
                        low = Vector2.Min(low, point);
                        high = Vector2.Max(high, point);
                    }
                }
            }

            low = Vector2.Max(Vector2.Zero, Vector2.Max(new(bounds.X, bounds.Y), low));
            high = Vector2.Min(new(_target.Description.Width, _target.Description.Height), Vector2.Min(new(bounds.Z, bounds.W), high));
            if (low.X >= high.X || low.Y >= high.Y)
            {
                _geometryMilliseconds += Stopwatch.GetElapsedTime(geometryStarted).TotalMilliseconds;
                shape++;
                continue;
            }

            Vector4 tight = new(MathF.Floor(low.X), MathF.Floor(low.Y), MathF.Ceiling(high.X) - MathF.Floor(low.X), MathF.Ceiling(high.Y) - MathF.Floor(low.Y));
            data[shape * 7] = new(1, 0, 0, 0);
            data[(shape * 7) + 1] = new(0, 1, 0, 0);
            data[(shape * 7) + 2] = tight;
            data[(shape * 7) + 3] = new(tight.X, tight.Y, 1, 0);
            data[(shape * 7) + 4] = color;
            data[(shape * 7) + 6] = bounds;
            Vector4[] edges = retained?.Edges ?? (_method == FillMethod2D.CurveCompute ? [] : FillExperimentGeometry2D.Edges(fill.Path, transform));
            if (retained is not null)
            {
                data[shape * 7] = new(1, 0, transform.M31, transform.M32);
            }

            _geometryMilliseconds += Stopwatch.GetElapsedTime(geometryStarted).TotalMilliseconds;
            if (_method == FillMethod2D.CpuScanline)
            {
                Vector4[] strips = FillExperimentGeometry2D.Scanline(edges, fill.Rule, (int)_target.Description.Width, (int)_target.Description.Height, new(low, high.X, high.Y), color);
                Align(data, 2);
                _parts.Add(new(shape, data.Count / 2, strips.Length / 2, fill.Rule));
                data.AddRange(strips);
                GeometryCount += edges.Length;
            }
            else if (_method == FillMethod2D.StencilCover)
            {
                Align(data, 2);
                int cover = data.Count / 2;
                data.Add(tight * 4);
                data.Add(Vector4.Zero);
                data.Add(tight * 4);
                data.Add(Vector4.One);
                _parts.Add(new(shape, data.Count, edges.Length, fill.Rule, Cover: cover, Bounds: tight));
                data.AddRange(edges);
                GeometryCount += edges.Length;
            }
            else if (_method == FillMethod2D.GpuScanline)
            {
                long candidatesStarted = Stopwatch.GetTimestamp();
                if (atlasX + (int)tight.Z > 2048)
                {
                    atlasX = 0;
                    atlasY += shelfHeight;
                    shelfHeight = 0;
                }

                if (atlasY + (int)tight.W > 2048)
                {
                    FlushScanlineBatch();
                }

                data[(shape * 7) + 3] = new(atlasX, atlasY, 1, 0);
                atlasX += (int)tight.Z;
                shelfHeight = Math.Max(shelfHeight, (int)tight.W);
                int firstGeometry = retained?.First ?? data.Count;
                if (retained is null)
                {
                    data.AddRange(edges);
                }

                GeometryCount += edges.Length;

                // Row descriptors are written once at the end of their ordered batch.
                List<uint>?[] candidates = retained is null ? new List<uint>?[(int)tight.W] : [];
                for (int index = 0; retained is null && index < edges.Length; index++)
                {
                    Vector4 edge = edges[index];
                    if (edge.Y == edge.W)
                    {
                        continue;
                    }

                    int firstRow = (int)Math.Clamp(MathF.Floor(MathF.Min(edge.Y, edge.W)), tight.Y, tight.Y + tight.W);
                    int lastRow = (int)Math.Clamp(MathF.Ceiling(MathF.Max(edge.Y, edge.W)), tight.Y, tight.Y + tight.W);
                    for (int y = firstRow; y < lastRow; y++)
                    {
                        if (_preparationBudget is not null && (y & 31) == 0)
                        {
                            await _preparationBudget.CheckpointAsync().ConfigureAwait(false);
                        }

                        (candidates[y - (int)tight.Y] ??= []).Add((uint)(firstGeometry + index));
                    }
                }

                List<uint> retainedRow = _rowScratch;
                for (int y = (int)tight.Y; y < tight.Y + tight.W; y++)
                {
                    if (_preparationBudget is not null && (y & 31) == 0)
                    {
                        await _preparationBudget.CheckpointAsync().ConfigureAwait(false);
                    }

                    if (_retainRowPlans && retained is not null && tight.W >= 64 && Math.Abs(transform.M32) < 8192)
                    {
                        int shift = (int)MathF.Floor(transform.M32);
                        int local = y - shift;
                        int blockIndex = (int)Math.Floor((double)local / ScanlineGeometryCache2D.RowBlockSize);
                        if (local > -8192 && local < 8192 && _scanlineGeometry!.GetBlock(retained, blockIndex, retainedRow) is { } block)
                        {
                            int end = Math.Min((int)(tight.Y + tight.W) - shift, (blockIndex + 1) * ScanlineGeometryCache2D.RowBlockSize);
                            for (int bucket = 0; bucket < block.Groups.Length; bucket++)
                            {
                                if (block.Groups[bucket] is not { } group)
                                {
                                    continue;
                                }

                                int firstRow = group.LowerBound(local), endRow = group.LowerBound(end);
                                if (endRow == firstRow)
                                {
                                    continue;
                                }

                                List<Vector4> ranges = _rowRanges[bucket];
                                int previousEnd = ranges.Count == 0 ? 0 : BitConverter.SingleToInt32Bits(ranges[^1].X);
                                ranges.Add(Bits((uint)(previousEnd + endRow - firstRow), ((uint)shape * 2) + (fill.Rule == FillRule2D.EvenOdd ? 1u : 0u), (uint)(group.First + firstRow), unchecked((uint)shift)));
                                Candidates += group.Prefix[endRow] - group.Prefix[firstRow];
                            }

                            y = end + shift - 1;
                            continue;
                        }
                    }

                    int first = retained is null ? data.Count : data.Count * 4;
                    List<uint>? row = null;
                    ScanlineGeometryCache2D.Row? cachedRow = retained is null ? null : _scanlineGeometry!.GetRow(retained, y, transform.M32, retainedRow, (int)tight.W);
                    if (cachedRow is { } cached)
                    {
                        first = cached.First | int.MinValue;
                    }
                    else if (retained is not null)
                    {
                        retainedRow.Clear();
                        retained.Candidates(y, y + 1, transform.M32, retainedRow);
                        row = retainedRow;
                    }
                    else
                    {
                        row = candidates[y - (int)tight.Y];
                    }

                    uint shapeAndRule = ((uint)shape * 2) + (fill.Rule == FillRule2D.EvenOdd ? 1u : 0u);
                    int count = cachedRow?.Count ?? row?.Count ?? 0, padded = 1;
                    if (count > _rowLimit)
                    {
                        int masks = data.Count;
                        FillExperimentGeometry2D.AppendDenseRowMasks(data, retained is null ? data : _scanlineGeometry!.Data, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(row), retained is null ? Vector2.Zero : transform.Translation, tight, bounds, y, fill.Rule);
                        _rowBuckets[0].Add(Bits(shapeAndRule, (uint)y, (uint)masks, uint.MaxValue));
                        Candidates += count;
                        continue;
                    }

                    if (row is not null)
                    {
                        if (retained is not null)
                        {
                            for (int index = 0; index < row.Count; index += 4)
                            {
                                data.Add(Bits(row[index], index + 1 < row.Count ? row[index + 1] : 0, index + 2 < row.Count ? row[index + 2] : 0, index + 3 < row.Count ? row[index + 3] : 0));
                            }
                        }
                        else
                        {
                            foreach (uint edge in row)
                            {
                                data.Add(Bits(edge, 0, 0, 0));
                            }
                        }
                    }

                    while (padded < count)
                    {
                        padded *= 2;
                    }

                    Candidates += count;
                    _rowBuckets[BitOperations.Log2((uint)padded)].Add(Bits(shapeAndRule, (uint)y, (uint)first, (uint)count));
                }

                ScanlineGroup[]? descriptors = _batchScanline ? null : AppendRows();
                _parts.Add(new(shape, 0, 0, fill.Rule, Rows: descriptors));
                _candidatesMilliseconds += Stopwatch.GetElapsedTime(candidatesStarted).TotalMilliseconds;
            }
            else
            {
                Vector4[] geometry = _method == FillMethod2D.CurveCompute ? FillExperimentGeometry2D.Curves(fill.Path, transform) : FillExperimentGeometry2D.PackEdges(edges);
                Align(data, 3);
                int firstGeometry = data.Count / 3;
                data.AddRange(geometry);
                GeometryCount += geometry.Length / 3;
                int firstTask = data.Count;
                int columns = ((int)tight.Z + 15) / 16, rows = ((int)tight.W + 15) / 16;
                int tasks = columns * rows;
                data.AddRange(Enumerable.Repeat(default(Vector4), tasks));
                for (int y = 0; y < rows; y++)
                {
                    if (_preparationBudget is not null && (y & 31) == 0)
                    {
                        await _preparationBudget.CheckpointAsync().ConfigureAwait(false);
                    }

                    for (int x = 0; x < columns; x++)
                    {
                        int first = data.Count;
                        int tx = (int)tight.X + (x * 16), ty = (int)tight.Y + (y * 16);
                        for (int index = 0; index < geometry.Length / 3; index++)
                        {
                            Vector4 info = geometry[(index * 3) + 2];
                            if (info.Z > ty && info.Y < ty + 16 && info.W > tx)
                            {
                                data.Add(Bits((uint)(firstGeometry + index), 0, 0, 0));
                            }
                        }

                        int count = data.Count - first;
                        Candidates += count;
                        data[firstTask + (y * columns) + x] = Bits((uint)tx, (uint)ty, (uint)first, (uint)count);
                    }
                }

                // The compute shader reads its current shape metadata at slots 0..6.
                _parts.Add(new(shape, firstTask, tasks, fill.Rule));
            }

            shape++;
        }

        await FlushCommonAsync().ConfigureAwait(false);
        FlushScanlineBatch();
        _dataCount = Math.Max(1, data.Count);
        if (data.Count == 0)
        {
            data.Add(default);
        }

        long buffersStarted = Stopwatch.GetTimestamp();
        bool geometryResized = await PrepareGeometryAsync().ConfigureAwait(false);
        bool dataResized = _data is null || _data.Count < (ulong)data.Count;
        bool rebuildResources = geometryResized || dataResized;
        if (dataResized)
        {
            ClearData();
            ulong limit = Math.Min(_device.Caps.MaxBufferSize, _device.Caps.MaxStorageBufferBindingSize) / 16;
            if ((ulong)data.Count > limit)
            {
                throw new NotSupportedException("Fill inputs exceed the device storage buffer limit.");
            }

            ulong capacity = Math.Max((ulong)data.Count, Math.Min(limit, (ulong)data.Count + ((ulong)data.Count / 4) + 256));
            _upload = _device.CreateBuffer<Vector4>(new() { Count = capacity, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
            _data = _device.CreateBuffer<Vector4>(new() { Count = capacity, Usage = BufferUsage.CopyDestination | BufferUsage.ShaderRead, Memory = MemoryPreference.Automatic });
        }

        await _upload!.MapAsync().ConfigureAwait(false);
        _upload.CopyFrom(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(data));
        _upload.Unmap();
        _dataPending = true;
        UploadBytes = (data.Count + (long)_geometryCopyCount) * 16L;
        if (!rebuildResources)
        {
            _source = source;
            _buffersMilliseconds = Stopwatch.GetElapsedTime(buffersStarted).TotalMilliseconds;
            return;
        }

        _plan = new(_device);
        _rasterResources = _plan.CreateShaderResources();
        _rasterResources.RegisterBuffer(_data!.SliceElements(0, _data.Count), reference => _rasterRef = reference);
        if (_resolve is not null)
        {
            _resolveResources = _plan.CreateShaderResources();
            _resolveResources.RegisterBuffer(_data.SliceElements(0, _data.Count), reference => _resolveRef = reference);
            if (_maskView is not null)
            {
                _resolveResources.RegisterTexture(_maskView, reference => _maskRef = reference);
                _resolveResources.RegisterSampler(_sampler!, reference => _samplerRef = reference);
            }
            else
            {
                _resolveResources.RegisterBuffer(_coverage!.SliceElements(0, _coverage.Count), reference => _coverageReadRef = reference);
                _computeResources = _plan.CreateShaderResources();
                _plan.ConfigureExecution(_computeResources, 0, graphics: false);
                _computeResources.RegisterBuffer(_data.SliceElements(0, _data.Count), reference => _computeRef = reference);
                if (_geometryData is not null)
                {
                    _computeResources.RegisterBuffer(_geometryData.SliceElements(0, _geometryData.Count), reference => _geometryRef = reference);
                }

                _computeResources.RegisterBuffer(_coverage.SliceElements(0, _coverage.Count), reference => _coverageWriteRef = reference, ArgumentBufferAccess.Write);
            }
        }

        _plan.Materialize(shareTables: false);
        _source = source;
        _buffersMilliseconds = Stopwatch.GetElapsedTime(buffersStarted).TotalMilliseconds;

        ScanlineGroup[] AppendRows()
        {
            var groups = new List<ScanlineGroup>(12);
            for (int bucket = 0; bucket < _rowBuckets.Length; bucket++)
            {
                List<Vector4> ranges = _rowRanges[bucket];
                if (ranges.Count != 0)
                {
                    groups.Add(new(1 << bucket, data.Count, BitConverter.SingleToInt32Bits(ranges[^1].X), Ranged: true));
                    data.Add(Bits((uint)ranges.Count, 0, 0, 0));
                    data.AddRange(ranges);
                    ranges.Clear();
                }

                List<Vector4> rows = _rowBuckets[bucket];
                if (rows.Count == 0)
                {
                    continue;
                }

                groups.Add(new(1 << bucket, data.Count, rows.Count));
                data.AddRange(rows);
                rows.Clear();
            }

            return groups.ToArray();
        }

        void FlushScanlineBatch()
        {
            if (_method != FillMethod2D.GpuScanline || batchFirst == _parts.Count)
            {
                return;
            }

            if (_batchScanline)
            {
                _scanlineBatches.Add(new(batchFirst, _parts.Count - batchFirst, AppendRows()));
            }

            batchFirst = _parts.Count;
            atlasX = atlasY = shelfHeight = 0;
        }

        async Task FlushCommonAsync()
        {
            if (pending.Count == 0)
            {
                return;
            }

            if (_common.Count <= common)
            {
                _common.Add(new(_device, _target, StrokeRenderingMethod2D.GpuPatches, comparePathContents: _scanlineGeometry is not null, shapeCache: _strokeGeometryCache, retainGeometry: _retainCpuPreparation, shared: _sharedStroke));
            }

            FlushScanlineBatch();
            long started = Stopwatch.GetTimestamp();
            if (_retainStrokePlacements && await _common[common].TryPreparePlacementsAsync(pending).ConfigureAwait(false))
            {
                _strokePlacementHits += pending.Count;
            }
            else
            {
                await _common[common].PrepareAsync(new(pending.Select(placement => placement.Resolve())), preparationBudget: _preparationBudget).ConfigureAwait(false);
            }

            _commonMilliseconds += Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            _strokeUncachedBuilds += _common[common].LastUncachedShapeBuilds;
            _strokeUncachedRegions += _common[common].LastUncachedRegionBuilds;
            StrokePreparationProfile2D profile = _common[common].LastPreparation;
            _commonPreparation = new(_commonPreparation.GeometryMilliseconds + profile.GeometryMilliseconds, _commonPreparation.LayoutMilliseconds + profile.LayoutMilliseconds, _commonPreparation.DescriptorsMilliseconds + profile.DescriptorsMilliseconds, _commonPreparation.UploadMilliseconds + profile.UploadMilliseconds, _commonPreparation.BindingsMilliseconds + profile.BindingsMilliseconds, _commonPreparation.ReusedLayout || profile.ReusedLayout);
            _parts.Add(new(-1, 0, 0, default, common++));
            pending.Clear();
            batchFirst = _parts.Count;
        }
    }

    private async Task<bool> PrepareGeometryAsync()
    {
        if (_scanlineGeometry is null)
        {
            return false;
        }

        int count = Math.Max(1, _scanlineGeometry.Data.Count);
        bool resized = _geometryData is null || _geometryData.Count < (ulong)count;
        if (resized)
        {
            _plan?.Dispose();
            _plan = null;
            _geometryData?.Dispose();
            _geometryUpload?.Dispose();

            // Grow independently of the per-frame task buffer, within 128 MiB.
            int capacity = Math.Min(8 * 1024 * 1024, Math.Max(count, count + (count / 2)));
            _geometryData = _device.CreateBuffer<Vector4>(new() { Count = (ulong)capacity, Usage = BufferUsage.CopyDestination | BufferUsage.ShaderRead, Memory = MemoryPreference.Automatic });
            _geometryUpload = _device.CreateBuffer<Vector4>(new() { Count = (ulong)capacity, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
            _geometryUploaded = 0;
            _geometryUsed = false;
        }

        _geometryCopyFirst = _geometryUploaded;
        _geometryCopyCount = _scanlineGeometry.Data.Count - _geometryUploaded;
        if (_geometryCopyCount > 0)
        {
            await _geometryUpload!.MapAsync().ConfigureAwait(false);
            _geometryUpload.SliceElements((ulong)_geometryCopyFirst, (ulong)_geometryCopyCount).CopyFrom(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_scanlineGeometry.Data).Slice(_geometryCopyFirst));
            _geometryUpload.Unmap();
        }

        return resized;
    }

    private void ClearData()
    {
        ClearCoverageCache();
        _plan?.Dispose();
        _plan = null;
        _data?.Dispose();
        _data = null;
        _upload?.Dispose();
        _upload = null;
    }

    private void RecordStencil(IGraphicsCommandBuffer commands, Part part)
    {
        var write = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
        var read = new BarrierScope(PipelineStage.FragmentShader, ResourceAccess.ShaderRead);
        var ds = new BarrierScope(PipelineStage.DepthStencil, ResourceAccess.DepthStencilRead | ResourceAccess.DepthStencilWrite);
        commands.Barrier(new TextureBarrierDesc { Texture = _mask!, Range = new(0, 1, 0, 1), BeforeState = _maskUsed ? TextureState.Sampled : TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = _maskUsed ? read : default, After = write });
        commands.Barrier(new TextureBarrierDesc { Texture = _depth!, Range = new(0, 1, 0, 1), BeforeState = _maskUsed ? TextureState.DepthStencilAttachment : TextureState.Undefined, AfterState = TextureState.DepthStencilAttachment, Before = _maskUsed ? ds : default, After = ds });
        IRenderEncoder mask = commands.BeginRenderPass(new()
        {
            ColorAttachments = [new() { View = _maskView!, LoadOp = _maskUsed ? AttachmentLoadOp.Load : AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }],
            DepthStencilAttachment = new() { View = _depthView!, DepthLoadOp = _maskUsed ? AttachmentLoadOp.Load : AttachmentLoadOp.Clear, StencilLoadOp = _maskUsed ? AttachmentLoadOp.Load : AttachmentLoadOp.Clear },
        });
        var fanArgs = new StrokeStripArguments2D(_rasterRef!, new(_atlasSize), 1);
        SetState(mask, _strips!, _atlasSize, _atlasSize, false);
        _rasterResources!.Draw(mask, in fanArgs, 6, 1, firstInstance: (uint)part.Cover);
        bool evenOdd = part.Rule == FillRule2D.EvenOdd;
        var stencil = new DepthStencilStateDesc
        {
            StencilTestEnable = true,
            Front = new() { Pass = evenOdd ? StencilOperation.Invert : StencilOperation.IncrementWrap },
            Back = new() { Pass = evenOdd ? StencilOperation.Invert : StencilOperation.DecrementWrap },
        };
        SetState(mask, _fan!, _atlasSize, _atlasSize, false, stencil, write: false);
        mask.SetScissor(new((uint)part.Bounds.X * 4, (uint)part.Bounds.Y * 4, (uint)part.Bounds.Z * 4, (uint)part.Bounds.W * 4));
        if (part.Count != 0)
        {
            var windingArgs = new StrokeStripArguments2D(_rasterRef!, new(_atlasSize), (uint)part.Cover);
            _rasterResources!.Draw(mask, in windingArgs, 3, (uint)part.Count, firstInstance: (uint)part.First);
        }

        SetState(mask, _strips!, _atlasSize, _atlasSize, false, new()
        {
            StencilTestEnable = true,
            Front = new() { Compare = CompareFunction.NotEqual, Pass = StencilOperation.Zero },
            Back = new() { Compare = CompareFunction.NotEqual, Pass = StencilOperation.Zero },
            StencilReadMask = evenOdd ? 1u : 255u,
        });
        _rasterResources!.Draw(mask, in fanArgs, 6, 1, firstInstance: (uint)part.Cover + 1);
        mask.End();
        commands.Barrier(new TextureBarrierDesc { Texture = _mask!, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.Sampled, Before = write, After = read });
        _maskUsed = true;
        IRenderEncoder resolve = OutputPass(commands);
        SetState(resolve, _resolve!, _target.Description.Width, _target.Description.Height, true);
        if (_presentationClip is { } clip)
        {
            resolve.SetScissor(clip);
        }

        var args = new StrokeResolveArguments2D(_resolveRef!, _maskRef!, _samplerRef!, new(_target.Description.Width, _target.Description.Height), new(_atlasSize), (uint)part.Shape);
        _resolveResources!.Draw(resolve, in args, 6, 1);
        resolve.End();
    }

    private void RecordScanlineBatch(IGraphicsCommandBuffer commands, ScanlineBatch batch)
    {
        CachedCoverage? cached = batch.Coverage;
        if (cached is { Ready: true })
        {
            CoverageCacheHits++;
        }
        else if (!ReferenceEquals(cached?.RecordedCommands, commands))
        {
            var read = new BarrierScope(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead);
            var write = new BarrierScope(PipelineStage.ComputeShader, ResourceAccess.ShaderRead | ResourceAccess.ShaderWrite);
            IGraphicsBuffer<uint> coverage = cached?.Buffer ?? _coverage!;
            bool used = cached?.Used ?? _coverageState.Used;
            BarrierScope previous = used ? read : default;
            if (cached is not null)
            {
                var copy = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
                commands.Barrier(new BufferBarrierDesc<uint> { Buffer = coverage.SliceElements(0, coverage.Count), Before = previous, After = copy });
                cached.CopyMetadata(commands);
                previous = copy;
            }

            if (cached is null || cached.Layout.HasRasterData)
            {
                commands.Barrier(new BufferBarrierDesc<uint> { Buffer = coverage.SliceElements(0, coverage.Count), Before = previous, After = write });
                IComputeEncoder compute = commands.BeginComputePass(new() { Label = "drawing2d.scanline-batch" });
                try
                {
                    compute.SetPipeline(_compute!);
                    foreach (ScanlineGroup group in batch.Groups)
                    {
                        uint tuning = (_scanlineGeometry is null ? 0u : 1u) | (group.Ranged ? 2u : 0u) | (cached is null ? 0u : 4u);
                        var args = new StrokeComputeArguments2D(cached is null ? _geometryRef ?? _computeRef! : cached.Geometry ?? cached.FrameWrite!, cached?.FrameWrite ?? _computeRef!, cached?.Write ?? _coverageWriteRef!, (uint)group.First, (uint)group.Count, (uint)group.Padded, tuning);
                        (cached?.Compute ?? _computeResources!).Dispatch(compute, in args, Math.Min(65535u, (uint)group.Count), ((uint)group.Count + 65534) / 65535);
                        CoverageDispatches++;
                    }
                }
                finally
                {
                    compute.End();
                }

                previous = write;
                CoverageComputeBatches++;
            }

            commands.Barrier(new BufferBarrierDesc<uint> { Buffer = coverage.SliceElements(0, coverage.Count), Before = previous, After = read });
            if (cached is not null)
            {
                cached.Used = true;
                cached.RecordedCommands = commands;
            }
            else
            {
                _coverageState.Used = true;
            }
        }

        IRenderEncoder resolve = OutputPass(commands);
        try
        {
            SetState(resolve, _resolve!, _target.Description.Width, _target.Description.Height, true);
            if (_presentationClip is { } clip)
            {
                resolve.SetScissor(clip);
            }

            // Resolve in painter order; invisible shapes may leave gaps in metadata.
            for (int index = batch.First; index < batch.First + batch.Count; index++)
            {
                int firstShape = _parts[index].Shape;
                int count = 1;
                while (index + 1 < batch.First + batch.Count && _parts[index + 1].Shape == firstShape + count)
                {
                    index++;
                    count++;
                }

                DrawCoverageResolve(resolve, (uint)firstShape, (uint)count, cached);
            }
        }
        finally
        {
            resolve.End();
        }
    }

    private void RecordCompute(IGraphicsCommandBuffer commands, Part part)
    {
        var read = new BarrierScope(PipelineStage.FragmentShader, ResourceAccess.ShaderRead);
        var write = new BarrierScope(PipelineStage.ComputeShader, ResourceAccess.ShaderWrite);
        commands.Barrier(new BufferBarrierDesc<uint> { Buffer = _coverage!.SliceElements(0, _coverage.Count), Before = _coverageState.Used ? read : default, After = write });
        IComputeEncoder compute = commands.BeginComputePass(new() { Label = "drawing2d.fill-compute" });
        compute.SetPipeline(_compute!);

        // Tuning carries the shape index; all geometry is already in pixel space.
        if (part.Rows is { } rows)
        {
            foreach (ScanlineGroup group in rows)
            {
                var args = new StrokeComputeArguments2D(_geometryRef ?? _computeRef!, _computeRef!, _coverageWriteRef!, (uint)group.First, (uint)group.Count, (uint)group.Padded, (_scanlineGeometry is null ? 0u : 1u) | (group.Ranged ? 2u : 0u));
                _computeResources!.Dispatch(compute, in args, (uint)group.Count);
            }
        }
        else
        {
            var args = new StrokeComputeArguments2D(_computeRef!, _computeRef!, _coverageWriteRef!, (uint)part.First, (uint)part.Count, part.Rule == FillRule2D.EvenOdd ? 1u : 0u, (uint)part.Shape);
            _computeResources!.Dispatch(compute, in args, Math.Min(65535u, (uint)part.Count), ((uint)part.Count + 65534) / 65535);
        }

        compute.End();
        commands.Barrier(new BufferBarrierDesc<uint> { Buffer = _coverage.SliceElements(0, _coverage.Count), Before = write, After = read });
        _coverageState.Used = true;
        IRenderEncoder resolve = OutputPass(commands);
        SetState(resolve, _resolve!, _target.Description.Width, _target.Description.Height, true);
        if (_presentationClip is { } clip)
        {
            resolve.SetScissor(clip);
        }

        DrawCoverageResolve(resolve, (uint)part.Shape, 1);
        resolve.End();
    }

    private IRenderEncoder OutputPass(IGraphicsCommandBuffer commands) => commands.BeginRenderPass(new() { Label = "drawing2d.fill-resolve", ColorAttachments = [new() { View = _frameOutputView ?? _capture.View, LoadOp = AttachmentLoadOp.Load, StoreOp = AttachmentStoreOp.Store }] });

    private IGraphicsShader Shader(string name) => Own(_device.CreateShader(DrawingShaders2D.Get(name)));

    private IGraphicsPipeline Pipeline(string vertex, string fragment) => Own(_device.CreateGraphicsPipeline(new() { VertexShader = Shader(vertex), FragmentShader = Shader(fragment) }));

    private T Own<T>(T value)
        where T : IDisposable
    {
        _owned.Add(value);
        return value;
    }

    private sealed record ScanlineBatch(int First, int Count, ScanlineGroup[] Groups)
    {
        internal CachedCoverage? Coverage { get; set; }

        internal ScanlineCoveragePlan2D? CoverageLayout { get; set; }
    }

    private sealed record ScanlineGroup(int Padded, int First, int Count, bool Ranged = false);

    private sealed class CoverageState
    {
        internal bool Used { get; set; }
    }

    private sealed record Part(int Shape, int First, int Count, FillRule2D Rule, int Common = -1, int Cover = 0, Vector4 Bounds = default, ScanlineGroup[]? Rows = null);
}
