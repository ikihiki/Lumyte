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

    internal int CachedCoverageBatches => _scanlineBatches.Count(batch => batch.Coverage is not null);

    internal long CachedCoverageBytes => _scanlineBatches.Sum(batch => (long)(batch.Coverage?.Buffer.SizeInBytes ?? 0));

    // Buffers, two private argument-table scopes per batch and their CPU metadata
    // are optional resident storage, reserved separately from mandatory geometry.
    internal long CoverageCacheBudgetBytes
    {
        get
        {
            if (_coverageCacheBudgetBytes < 0)
            {
                _coverageCacheBudgetBytes = _scanlineBatches.Count == 0 ? 0 : 512 + _scanlineBatches.Sum(batch =>
                {
                    (uint width, uint height) = CoverageSize(batch);
                    return ((long)width * height * 4) + 4096;
                });
            }

            return _coverageCacheBudgetBytes;
        }
    }

    internal void EnableCoverageCache()
    {
        if (_method != FillMethod2D.GpuScanline || !_batchScanline || _coverageCachePlan is not null || _scanlineBatches.Count == 0)
        {
            return;
        }

        // Called only after the scene has reserved both the prepared asset and
        // this optional cache. All resources remain owned by that same asset.
        _coverageCachePlan = new(_device);
        try
        {
            foreach (ScanlineBatch batch in _scanlineBatches)
            {
                (uint width, uint height) = CoverageSize(batch);
                IGraphicsBuffer<uint> buffer = _device.CreateBuffer<uint>(new() { Count = (ulong)width * height, Usage = BufferUsage.ShaderRead | BufferUsage.ShaderWrite, Memory = MemoryPreference.Automatic });
                var cached = new CachedCoverage(buffer, width, _coverageCachePlan.CreateShaderResources(), _coverageCachePlan.CreateShaderResources());
                batch.Coverage = cached;
                _coverageCachePlan.ConfigureExecution(cached.Compute, 0, graphics: false);
                cached.Compute.RegisterBuffer(_data!.SliceElements(0, _data.Count), reference => cached.FrameWrite = reference);
                if (_geometryData is not null)
                {
                    cached.Compute.RegisterBuffer(_geometryData.SliceElements(0, _geometryData.Count), reference => cached.Geometry = reference);
                }

                cached.Compute.RegisterBuffer(buffer.SliceElements(0, buffer.Count), reference => cached.Write = reference, ArgumentBufferAccess.Write);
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

    private (uint Width, uint Height) CoverageSize(ScanlineBatch batch)
    {
        uint width = 1, height = 1;
        for (int index = batch.First; index < batch.First + batch.Count; index++)
        {
            int shape = _parts[index].Shape;
            Vector4 bounds = _frameData[(shape * 7) + 2], atlas = _frameData[(shape * 7) + 3];
            width = Math.Max(width, (uint)(atlas.X + bounds.Z));
            height = Math.Max(height, (uint)(atlas.Y + bounds.W));
        }

        return (width, height);
    }

    private void CompleteCoverageCache()
    {
        foreach (ScanlineBatch batch in _scanlineBatches)
        {
            if (batch.Coverage is { Recorded: true } cached)
            {
                cached.Ready = true;
                cached.Recorded = false;
            }
        }
    }

    private void ClearCoverageCache()
    {
        _coverageCacheBudgetBytes = -1;
        _coverageCachePlan?.Dispose();
        _coverageCachePlan = null;
        foreach (ScanlineBatch batch in _scanlineBatches)
        {
            batch.Coverage?.Buffer.Dispose();
            batch.Coverage = null;
        }
    }

    private sealed class CachedCoverage(IGraphicsBuffer<uint> buffer, uint pitch, ShaderResources compute, ShaderResources resolve)
    {
        internal IGraphicsBuffer<uint> Buffer { get; } = buffer;

        internal uint Pitch { get; } = pitch;

        internal ShaderResources Compute { get; } = compute;

        internal ShaderResources Resolve { get; } = resolve;

        internal IGpuRef<Vector4>? FrameWrite { get; set; }

        internal IGpuRef<Vector4>? Geometry { get; set; }

        internal IGpuRef<uint>? Write { get; set; }

        internal IGpuRef<Vector4>? FrameRead { get; set; }

        internal IGpuRef<uint>? Read { get; set; }

        internal bool Used { get; set; }

        internal bool Recorded { get; set; }

        internal bool Ready { get; set; }
    }
}
