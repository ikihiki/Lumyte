using System.Diagnostics;
using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

internal sealed partial class FillMethodRenderer2D
{
    private ArgumentTablePlan? _coverageCachePlan;
    private List<IGraphicsBuffer<uint>>? _coverageUploads;
    private IGraphicsCommandBuffer? _coverageCommands;
    private long _coverageCacheBudgetBytes = -1;

    internal int CoverageCacheHits { get; private set; }

    internal int CoverageComputeBatches { get; private set; }

    internal int CoverageDispatches { get; private set; }

    internal double CoveragePlanningMilliseconds { get; private set; }

    internal int CachedCoverageBatches => _scanlineBatches.Count(batch => batch.Coverage is not null);

    internal long CachedCoverageBytes => _scanlineBatches.Sum(batch => (long)(batch.Coverage?.Buffer.SizeInBytes ?? 0));

    internal long DenseCoverageBytes => _scanlineBatches.Sum(batch => batch.Coverage?.Layout.DenseBytes ?? 0);

    internal int CoverageEmptyTiles => _scanlineBatches.Sum(batch => batch.Coverage?.Layout.EmptyTiles ?? 0);

    internal int CoverageFullTiles => _scanlineBatches.Sum(batch => batch.Coverage?.Layout.FullTiles ?? 0);

    internal int CoverageEdgeTiles => _scanlineBatches.Sum(batch => batch.Coverage?.Layout.EdgeTiles ?? 0);

    internal int CoverageDenseShapes => _scanlineBatches.Sum(batch => batch.Coverage?.Layout.DenseShapes ?? 0);

    // Optional masks, upload buffers, CPU metadata and private argument tables
    // are charged together at their peak, including the transient staging storage.
    internal long CoverageCacheBudgetBytes
    {
        get
        {
            if (_coverageCacheBudgetBytes < 0)
            {
                PrepareCoveragePlans();
                _coverageCacheBudgetBytes = _scanlineBatches.Count == 0 ? 0 : 512 + _scanlineBatches.Sum(batch => batch.CoverageLayout!.BudgetBytes);
            }

            return _coverageCacheBudgetBytes;
        }
    }

    internal void DiscardCoveragePlans()
    {
        foreach (ScanlineBatch batch in _scanlineBatches)
        {
            if (batch.Coverage is null)
            {
                batch.CoverageLayout = null;
            }
        }
    }

    internal void EnableCoverageCache()
    {
        if (_method != FillMethod2D.GpuScanline || !_batchScanline || _coverageCachePlan is not null || _scanlineBatches.Count == 0)
        {
            return;
        }

        PrepareCoveragePlans();
        _coverageCachePlan = new(_device);
        try
        {
            foreach (ScanlineBatch batch in _scanlineBatches)
            {
                ScanlineCoveragePlan2D layout = batch.CoverageLayout!;
                IGraphicsBuffer<uint> buffer = _device.CreateBuffer<uint>(new() { Count = (ulong)layout.Words, Usage = BufferUsage.ShaderRead | BufferUsage.ShaderWrite | BufferUsage.CopyDestination, Memory = MemoryPreference.Automatic });
                var cached = new CachedCoverage(buffer, layout, _coverageCachePlan.CreateShaderResources(), _coverageCachePlan.CreateShaderResources());
                batch.Coverage = cached;
                _coverageCachePlan.ConfigureExecution(cached.Compute, 0, graphics: false);
                cached.Compute.RegisterBuffer(_data!.SliceElements(0, _data.Count), reference => cached.FrameWrite = reference);
                if (_geometryData is not null)
                {
                    cached.Compute.RegisterBuffer(_geometryData.SliceElements(0, _geometryData.Count), reference => cached.Geometry = reference);
                }

                cached.Compute.RegisterBuffer(buffer.SliceElements(0, buffer.Count), reference => cached.Write = reference, ArgumentBufferAccess.ReadWrite);
                cached.Resolve.RegisterBuffer(_data.SliceElements(0, _data.Count), reference => cached.FrameRead = reference);
                cached.Resolve.RegisterBuffer(buffer.SliceElements(0, buffer.Count), reference => cached.Read = reference);
            }

            StageCoverageMetadata();
            _coverageCachePlan.Materialize(shareTables: false);
        }
        catch
        {
            ClearCoverageCache();
            throw;
        }
    }

    private void StageCoverageMetadata()
    {
        _coverageUploads = [];
        BufferLayout<uint> layout = _device.GetBufferLayout<uint>();
        ulong limit = Math.Min(_device.Caps.MaxBufferSize, int.MaxValue) / layout.ElementStrideInBytes;
        for (int first = 0; first < _scanlineBatches.Count;)
        {
            // Pack complete metadata ranges. Split rather than padding beyond the reserved budget.
            int end = first;
            ulong words = 0;
            while (end < _scanlineBatches.Count)
            {
                ulong count = (ulong)_scanlineBatches[end].Coverage!.Layout.Metadata.Length;
                if (end > first && (words % layout.CopyOffsetAlignmentInElements != 0 || words + count > limit))
                {
                    break;
                }

                words += count;
                end++;
            }

            IGraphicsBuffer<uint> upload = _device.CreateBuffer<uint>(new() { Count = words, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
            _coverageUploads.Add(upload);
            upload.MapAsync().GetAwaiter().GetResult();
            try
            {
                ulong offset = 0;
                for (; first < end; first++)
                {
                    CachedCoverage cached = _scanlineBatches[first].Coverage!;
                    cached.Upload = upload.SliceElements(offset, (ulong)cached.Layout.Metadata.Length);
                    cached.Upload.CopyFrom(cached.Layout.Metadata);
                    offset += cached.Upload.Count;
                }
            }
            finally
            {
                upload.Unmap();
            }
        }
    }

    private void PrepareCoveragePlans()
    {
        if (_scanlineBatches.Count == 0 || _scanlineBatches.All(batch => batch.CoverageLayout is not null))
        {
            return;
        }

        long started = Stopwatch.GetTimestamp();
        try
        {
            // Reuse the flattened geometry already prepared for the original
            // scanline path. This work is never performed when caching is off.
            var shapes = new Dictionary<int, ScanlineCoveragePlan2D.Shape>();
            Matrix3x2 pixels = Matrix3x2.CreateScale(_target.PixelScale) * Matrix3x2.CreateTranslation(-_target.PixelOrigin);
            int shape = 0;
            foreach (DrawingCommandPlacement2D placement in _source!.Placements())
            {
                if (placement.Command is not FillPathCommand2D fill)
                {
                    continue;
                }

                Vector4 bounds = _frameData[(shape * 7) + 2];
                if (bounds.Z > 0 && bounds.W > 0)
                {
                    Matrix3x2 transform = placement.State.Transform * pixels;
                    ScanlineGeometryCache2D.Entry? retained = _scanlineGeometry?.Get(fill.Path, transform, placement.State.Precomputation);
                    Vector4[] edges = retained?.Edges ?? FillExperimentGeometry2D.Edges(fill.Path, transform);
                    Vector2 shift = retained is null ? Vector2.Zero : transform.Translation;
                    shapes.Add(shape, new(shape, bounds, _frameData[(shape * 7) + 6], edges, shift, fill.Rule));
                }

                shape++;
            }

            var selected = new List<ScanlineCoveragePlan2D.Shape>();
            foreach (ScanlineBatch batch in _scanlineBatches)
            {
                if (batch.CoverageLayout is not null)
                {
                    continue;
                }

                selected.Clear();
                selected.EnsureCapacity(batch.Count);
                for (int index = batch.First; index < batch.First + batch.Count; index++)
                {
                    selected.Add(shapes[_parts[index].Shape]);
                }

                batch.CoverageLayout = ScanlineCoveragePlan2D.Build(selected);
            }
        }
        finally
        {
            CoveragePlanningMilliseconds += Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }
    }

    private void CompleteCoverageCache()
    {
        _coverageWaveCommands = null;
        if (_coverageCommands is null)
        {
            return;
        }

        bool pending = false;
        foreach (ScanlineBatch batch in _scanlineBatches)
        {
            CachedCoverage cached = batch.Coverage!;
            if (ReferenceEquals(cached.RecordedCommands, _coverageCommands))
            {
                cached.Ready = true;
                cached.Upload = default;
            }

            cached.RecordedCommands = null;
            pending |= !cached.Ready;
        }

        _coverageCommands = null;
        _dataPending = false;
        if (_geometryCopyCount != 0)
        {
            _geometryUploaded = _scanlineGeometry!.Data.Count;
            _geometryCopyCount = 0;
        }

        if (!pending)
        {
            ReleaseCoverageUploads();
        }
    }

    private void ReleaseCoverageUploads()
    {
        if (_coverageUploads is not null)
        {
            foreach (IGraphicsBuffer<uint> upload in _coverageUploads)
            {
                upload.Dispose();
            }

            _coverageUploads = null;
        }
    }

    private void ClearCoverageCache()
    {
        _coverageWaveCommands = null;
        _coverageCommands = null;
        ReleaseCoverageUploads();
        _coverageCacheBudgetBytes = -1;
        CoveragePlanningMilliseconds = 0;
        _coverageCachePlan?.Dispose();
        _coverageCachePlan = null;
        foreach (ScanlineBatch batch in _scanlineBatches)
        {
            batch.Coverage?.Buffer.Dispose();
            batch.Coverage = null;
            batch.CoverageLayout = null;
        }
    }

    private sealed class CachedCoverage(IGraphicsBuffer<uint> buffer, ScanlineCoveragePlan2D layout, ShaderResources compute, ShaderResources resolve)
    {
        internal IGraphicsBuffer<uint> Buffer { get; } = buffer;

        internal ScanlineCoveragePlan2D Layout { get; } = layout;

        internal ShaderResources Compute { get; } = compute;

        internal ShaderResources Resolve { get; } = resolve;

        internal BufferSlice<uint> Upload { get; set; }

        internal IGpuRef<Vector4>? FrameWrite { get; set; }

        internal IGpuRef<Vector4>? Geometry { get; set; }

        internal IGpuRef<uint>? Write { get; set; }

        internal IGpuRef<Vector4>? FrameRead { get; set; }

        internal IGpuRef<uint>? Read { get; set; }

        internal IGraphicsCommandBuffer? RecordedCommands { get; set; }

        internal bool Used { get; set; }

        internal bool Ready { get; set; }

        internal void CopyMetadata(IGraphicsCommandBuffer commands)
        {
            commands.Barrier(new BufferBarrierDesc<uint> { Buffer = Upload, Before = new(PipelineStage.Host | PipelineStage.Copy, ResourceAccess.HostWrite | ResourceAccess.CopyRead), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
            commands.CopyBuffer(Upload, Buffer.SliceElements(0, Upload.Count));
        }
    }
}
