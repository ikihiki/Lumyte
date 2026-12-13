using System.Diagnostics;
using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

internal sealed partial class FillMethodRenderer2D
{
    private ArgumentTablePlan? _coverageCachePlan;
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
    // are charged together and live exactly as long as the prepared asset.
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
                cached.Upload = _device.CreateBuffer<uint>(new() { Count = (ulong)layout.Metadata.Length, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
                cached.Upload.MapAsync().GetAwaiter().GetResult();
                cached.Upload.CopyFrom(layout.Metadata);
                cached.Upload.Unmap();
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

            _coverageCachePlan.Materialize(shareTables: false);
        }
        catch
        {
            ClearCoverageCache();
            throw;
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

            foreach (ScanlineBatch batch in _scanlineBatches)
            {
                batch.CoverageLayout ??= ScanlineCoveragePlan2D.Build(_parts.Skip(batch.First).Take(batch.Count).Select(part => shapes[part.Shape]).ToArray());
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
        foreach (ScanlineBatch batch in _scanlineBatches)
        {
            if (batch.Coverage is { Recorded: true } cached)
            {
                cached.Ready = true;
                cached.Recorded = false;
                cached.PrecomputedCommands = null;
            }
        }
    }

    private void ClearCoverageCache()
    {
        _coverageCacheBudgetBytes = -1;
        CoveragePlanningMilliseconds = 0;
        _coverageCachePlan?.Dispose();
        _coverageCachePlan = null;
        foreach (ScanlineBatch batch in _scanlineBatches)
        {
            batch.Coverage?.Upload?.Dispose();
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

        internal IGraphicsBuffer<uint>? Upload { get; set; }

        internal IGpuRef<Vector4>? FrameWrite { get; set; }

        internal IGpuRef<Vector4>? Geometry { get; set; }

        internal IGpuRef<uint>? Write { get; set; }

        internal IGpuRef<Vector4>? FrameRead { get; set; }

        internal IGpuRef<uint>? Read { get; set; }

        internal IGraphicsCommandBuffer? PrecomputedCommands { get; set; }

        internal bool Used { get; set; }

        internal bool Recorded { get; set; }

        internal bool Ready { get; set; }
    }
}
