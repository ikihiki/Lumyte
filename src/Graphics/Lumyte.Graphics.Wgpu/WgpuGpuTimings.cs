using System.Text.Json;
using Ahjo.Wgpu.Native;
using A = Ahjo.Wgpu;

namespace Lumyte.Graphics.Wgpu;

// Opt-in diagnostic capture. Durations are native render/compute pass timestamps, not
// CPU submission/wait times. No feature, allocations or readback in normal runs.
internal sealed unsafe class WgpuGpuTimings : IDisposable
{
    private const uint Capacity = 4096;
    private static readonly object _fileGate = new();
    private readonly WgpuDevice _owner;
    private readonly string _path;
    private readonly A.Buffer _resolve;
    private readonly A.Buffer _readback;
    private readonly WGPUQuerySetImpl* _queries;
    private readonly List<(uint Width, uint Height, bool Compute)> _passes = [];
    private A.BufferMapRequest _mapping;
    private Func<bool>? _complete;
    private bool _reported;
    private bool _disposed;

    internal WgpuGpuTimings(WgpuDevice owner, string path)
    {
        (_owner, _path) = (owner, path);
        var descriptor = new WGPUQuerySetDescriptor { type = WGPUQueryType.Timestamp, count = Capacity };
        _queries = WGPU.wgpuDeviceCreateQuerySet(owner.NativeDevice.Handle, &descriptor);
        if (_queries == null)
        {
            throw new InvalidOperationException("GPU timing query allocation failed.");
        }

        try
        {
            _resolve = owner.NativeDevice.CreateBuffer(new() { Size = Capacity * 8, Usage = A.BufferUsage.QueryResolve | A.BufferUsage.CopySrc });
            _readback = owner.NativeDevice.CreateBuffer(new() { Size = Capacity * 8, Usage = A.BufferUsage.CopyDst | A.BufferUsage.MapRead });
        }
        catch
        {
            if (_resolve.Handle != null)
            {
                _resolve.Dispose();
            }

            WGPU.wgpuQuerySetRelease(_queries);
            throw;
        }
    }

    internal static string? CapturePath => Environment.GetEnvironmentVariable("LUMYTE_WGPU_GPU_TIMINGS");

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (_complete is not null)
        {
            if (!_mapping.IsComplete)
            {
                throw new InvalidOperationException("Retire GPU timing mapping before disposal.");
            }

            _owner.UntrackRequest(_complete);
            _mapping.Dispose();
            _complete = null;
        }

        _readback.Dispose();
        _resolve.Dispose();
        WGPU.wgpuQuerySetRelease(_queries);
        _disposed = true;
    }

    internal WGPUPassTimestampWrites BeginPass(uint width, uint height, bool compute = false)
    {
        uint first = checked((uint)_passes.Count * 2);
        if (first + 2 > Capacity)
        {
            throw new NotSupportedException("GPU timing capture exceeds 2048 passes per command buffer.");
        }

        _passes.Add((width, height, compute));
        return new() { querySet = _queries, beginningOfPassWriteIndex = first, endOfPassWriteIndex = first + 1 };
    }

    internal void Resolve(WGPUCommandEncoderImpl* encoder)
    {
        if (_passes.Count == 0)
        {
            return;
        }

        uint count = checked((uint)_passes.Count * 2);
        WGPU.wgpuCommandEncoderResolveQuerySet(encoder, _queries, 0, count, _resolve.Handle, 0);
        WGPU.wgpuCommandEncoderCopyBufferToBuffer(encoder, _resolve.Handle, 0, _readback.Handle, 0, count * 8);
    }

    // Called only after the submission's native work-done callback. Keep the
    // submission pending until mapping retires, so disposal cannot race it.
    internal bool TryReport()
    {
        if (_reported || _passes.Count == 0)
        {
            return true;
        }

        if (_complete is null)
        {
            _mapping = _readback.BeginMap(A.MapMode.Read, 0, (nuint)(_passes.Count * 16));
            _complete = () => _mapping.IsComplete;
            _owner.TrackRequest(_complete);
        }

        if (!_mapping.IsComplete)
        {
            return false;
        }

        if (_mapping.Status != WGPUMapAsyncStatus.Success)
        {
            throw new InvalidOperationException($"GPU timing readback failed: {_mapping.Status}.");
        }

        ReadOnlySpan<ulong> ticks = _readback.GetConstMappedRange<ulong>(0, (nuint)(_passes.Count * 16));
        double[] milliseconds = new double[_passes.Count];
        for (int i = 0; i < milliseconds.Length; i++)
        {
            // Native WebGPU timestamp results are nanoseconds.
            milliseconds[i] = (ticks[(i * 2) + 1] - ticks[i * 2]) / 1_000_000d;
        }

        _readback.Unmap();
        _owner.UntrackRequest(_complete);
        _mapping.Dispose();
        _complete = null;
        _reported = true;
        string json = JsonSerializer.Serialize(new
        {
            totalMilliseconds = milliseconds.Sum(),
            computeMilliseconds = milliseconds.Where((_, index) => _passes[index].Compute).Sum(),
            renderMilliseconds = milliseconds.Where((_, index) => !_passes[index].Compute).Sum(),
            passMilliseconds = milliseconds,
            targets = _passes.Select(p => new { width = p.Width, height = p.Height, kind = p.Compute ? "compute" : "render" }),
        });
        lock (_fileGate)
        {
            File.AppendAllText(_path, json + Environment.NewLine);
        }

        return true;
    }
}
