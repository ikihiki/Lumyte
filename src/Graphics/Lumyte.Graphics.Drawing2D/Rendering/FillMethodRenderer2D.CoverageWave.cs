using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

internal sealed partial class FillMethodRenderer2D
{
    private IGraphicsComputePipeline? _sharedCoverageCompute;
    private IGraphicsCommandBuffer? _coverageWaveCommands;

    internal IEnumerable<CoverageWork> PendingCoverageWork()
    {
        for (int index = 0; index < _scanlineBatches.Count; index++)
        {
            if (_scanlineBatches[index].Coverage is { Ready: false, Layout.HasRasterData: true })
            {
                yield return new(this, index);
            }
        }
    }

    internal CoverageWave CreateCoverageWave(int capacity)
    {
        var artifact = ShaderArtifact.LoadEmbedded(typeof(Renderer2D).Assembly, "Lumyte.Drawing2D.fill-scanline-batch-compute.lshader");
        _sharedCoverageCompute ??= Own(_device.CreateComputePipeline(new() { ComputeShader = Own(_device.CreateShader(artifact)) }));
        return new(_device, _sharedCoverageCompute, artifact, capacity);
    }

    internal readonly record struct CoverageWork(FillMethodRenderer2D Renderer, int Batch);

    // Slots and packet allocations are reused only after completed submission.
    // Asset buffers remain borrowed, and are released from slots at that boundary.
    internal sealed class CoverageWave : IDisposable
    {
        private readonly IGraphicDevice _device;
        private readonly IGraphicsComputePipeline _pipeline;
        private readonly IArgumentTable _table;
        private readonly IGraphicsShaderDataBuffer<StrokeComputeArguments2D> _upload;
        private readonly IGraphicsShaderDataBuffer<StrokeComputeArguments2D> _data;
        private readonly List<CoverageWork> _work = [];
        private readonly List<(uint First, uint Count, uint Tasks, uint Padded, FillMethodRenderer2D Owner)> _groups = [];
        private IGpuRef<StrokeComputeArguments2D>? _packets;
        private int _slots;
        private uint _count;
        private bool _used;

        internal CoverageWave(IGraphicDevice device, IGraphicsComputePipeline pipeline, ShaderArtifact artifact, int capacity)
        {
            _device = device;
            _pipeline = pipeline;
            Capacity = capacity;
            IArgumentTable? table = null;
            IGraphicsShaderDataBuffer<StrokeComputeArguments2D>? upload = null;
            try
            {
                table = device.CreateArgumentTable(new() { BufferCapacity = checked((uint)(1 + (capacity * 3))), Label = "drawing2d.scanline-wave" });
                upload = device.CreateShaderDataBuffer<StrokeComputeArguments2D>(artifact, (ulong)(capacity * 24), MemoryPreference.Upload);
                _data = device.CreateShaderDataBuffer<StrokeComputeArguments2D>(artifact, (ulong)(capacity * 24));
                if (_data.ShaderElementStrideInBytes != 64 || upload.ShaderElementStrideInBytes != 64)
                {
                    _data.Dispose();
                    throw new NotSupportedException("Coverage packets require the canonical 64-byte shader ABI.");
                }

                _table = table;
                _upload = upload;
            }
            catch
            {
                upload?.Dispose();
                table?.Dispose();
                throw;
            }
        }

        internal int Capacity { get; }

        internal int WorkCount => _work.Count;

        internal int DispatchCount => _groups.Count;

        internal long PacketUploadBytes => _count * 64L;

        public void Dispose()
        {
            Reset();
            _data.Dispose();
            _upload.Dispose();
            _table.Dispose();
        }

        internal static int MaximumCapacity(IGraphicDevice device) => MaximumCapacity(device.Caps);

        internal static int MaximumCapacity(DeviceCaps caps)
        {
            ArgumentTableBindingLimits limits = caps.ArgumentTableBindingLimits;
            ulong buffers = Math.Min(limits.BufferSlots, limits.BuffersPerDraw);
            ulong reserved = limits.ReservedBindings + ((ulong)limits.MinimumTextureBindings * limits.TextureBindingWeight) + ((ulong)limits.MinimumSamplerBindings * limits.SamplerBindingWeight);
            if (reserved > limits.CombinedBindings || caps.MaxComputeWorkgroupsPerDimension < 65535 || limits.MinimumTextureBindings > limits.TexturesPerDraw || limits.MinimumSamplerBindings > limits.SamplersPerDraw)
            {
                return 0;
            }

            if (limits.BufferBindingWeight != 0)
            {
                buffers = Math.Min(buffers, (limits.CombinedBindings - reserved) / limits.BufferBindingWeight);
            }

            ulong bytes = Math.Min(caps.MaxBufferSize, Math.Min(caps.MaxStorageBufferBindingSize, limits.MaximumBufferRangeBytes));
            ulong capacity = buffers < 7 ? 0 : Math.Min(16, Math.Min((buffers - 1) / 3, bytes / (24 * 64)));
            return capacity < 2 ? 0 : (int)capacity;
        }

        internal static long BudgetBytes(int capacity) => 4096L + ((1 + (capacity * 3)) * 128L) + (capacity * 24L * ((64 * 2L) + 192));

        internal async ValueTask<bool> PrepareAsync(IReadOnlyList<CoverageWork> work, CancellationToken token)
        {
            if (_work.Count != 0)
            {
                throw new InvalidOperationException("A coverage wave must complete before its slots can be reused.");
            }

            if (work.Count < 2 || work.Count > Capacity || work.Any(item => !Compatible(item)))
            {
                return false;
            }

            var packets = new List<StrokeComputeArguments2D>();
            var references = new List<(CoverageWork Work, IGpuRef<Vector4> Geometry, IGpuRef<Vector4> Frame, IGpuRef<uint> Coverage)>();
            try
            {
                _slots = 1;
                foreach (CoverageWork item in work)
                {
                    FillMethodRenderer2D renderer = item.Renderer;
                    CachedCoverage cached = renderer._scanlineBatches[item.Batch].Coverage!;
                    IGraphicsBuffer<Vector4> geometry = renderer._geometryData ?? renderer._data!;
                    IGpuRef<Vector4> geometryRef = _table.WriteBuffer((uint)_slots++, geometry.SliceElements(0, geometry.Count));
                    IGpuRef<Vector4> frameRef = _table.WriteBuffer((uint)_slots++, renderer._data!.SliceElements(0, renderer._data.Count));
                    IGpuRef<uint> coverageRef = _table.WriteBuffer((uint)_slots++, cached.Buffer.SliceElements(0, cached.Buffer.Count), ShaderBufferAccess.ReadWrite);
                    references.Add((item, geometryRef, frameRef, coverageRef));
                }

                for (int bucket = 0; bucket < 12; bucket++)
                {
                    uint first = (uint)packets.Count, end = 0;
                    FillMethodRenderer2D? owner = null;
                    foreach ((CoverageWork item, IGpuRef<Vector4> geometry, IGpuRef<Vector4> frame, IGpuRef<uint> coverage) in references)
                    {
                        foreach (ScanlineGroup group in item.Renderer._scanlineBatches[item.Batch].Groups)
                        {
                            if (group.Padded != 1 << bucket)
                            {
                                continue;
                            }

                            end = checked(end + (uint)group.Count);
                            uint tuning = (item.Renderer._scanlineGeometry is null ? 0u : 1u) | (group.Ranged ? 2u : 0u) | 4u;

                            // MaximumPrimitives carries the packet's cumulative end;
                            // the actual padded size is uniform in dispatch arguments.
                            packets.Add(new(geometry, frame, coverage, (uint)group.First, (uint)group.Count, end, tuning));
                            owner ??= item.Renderer;
                        }
                    }

                    if (packets.Count != first)
                    {
                        if (((ulong)end + 65534) / 65535 > _device.Caps.MaxComputeWorkgroupsPerDimension)
                        {
                            Reset();
                            return false;
                        }

                        _groups.Add((first, (uint)packets.Count - first, end, 1u << bucket, owner!));
                    }
                }

                _count = (uint)packets.Count;
                if ((_count * 64UL) % Math.Max(1u, _device.Caps.ArgumentTableBindingLimits.BufferRangeSizeAlignment) != 0)
                {
                    Reset();
                    return false;
                }

                _packets = _table.WriteBuffer(0, _data.SliceElements(0, _count));
                await _upload.MapAsync(token).ConfigureAwait(false);
                try
                {
                    _upload.CopyFrom(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(packets));
                }
                finally
                {
                    _upload.Unmap();
                }

                _work.AddRange(work);
                return true;
            }
            catch
            {
                Reset();
                throw;
            }
        }

        internal void Record(IGraphicsCommandBuffer commands)
        {
            var read = new BarrierScope(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead);
            var write = new BarrierScope(PipelineStage.ComputeShader, ResourceAccess.ShaderRead | ResourceAccess.ShaderWrite);
            var copy = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
            foreach (CoverageWork item in _work)
            {
                item.Renderer.RecordPreparedUploads(commands);
                CachedCoverage cached = item.Renderer._scanlineBatches[item.Batch].Coverage!;
                commands.Barrier(new BufferBarrierDesc<uint> { Buffer = cached.Buffer.SliceElements(0, cached.Buffer.Count), Before = cached.Used ? read : default, After = copy });
                commands.Barrier(new BufferBarrierDesc<uint> { Buffer = cached.Upload!.SliceElements(0, cached.Upload.Count), Before = new(PipelineStage.Host | PipelineStage.Copy, ResourceAccess.HostWrite | ResourceAccess.CopyRead), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
                commands.CopyBuffer(cached.Upload!.SliceElements(0, cached.Upload.Count), cached.Buffer.SliceElements(0, cached.Upload.Count));
                commands.Barrier(new BufferBarrierDesc<uint> { Buffer = cached.Buffer.SliceElements(0, cached.Buffer.Count), Before = copy, After = write });
            }

            var computeRead = new BarrierScope(PipelineStage.ComputeShader, ResourceAccess.ShaderRead);
            commands.Barrier(new ShaderDataBufferBarrierDesc<StrokeComputeArguments2D> { Buffer = _data.SliceElements(0, _data.Count), Before = _used ? computeRead : default, After = copy });
            commands.Barrier(new ShaderDataBufferBarrierDesc<StrokeComputeArguments2D> { Buffer = _upload.SliceElements(0, _count), Before = new(PipelineStage.Host | PipelineStage.Copy, ResourceAccess.HostWrite | ResourceAccess.CopyRead), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
            commands.CopyBuffer(_upload.SliceElements(0, _count), _data.SliceElements(0, _count));
            commands.Barrier(new ShaderDataBufferBarrierDesc<StrokeComputeArguments2D> { Buffer = _data.SliceElements(0, _data.Count), Before = copy, After = computeRead });
            IComputeEncoder compute = commands.BeginComputePass(new() { Label = "drawing2d.scanline-shared" });
            try
            {
                compute.SetPipeline(_pipeline);
                compute.SetArgumentTable(_table);
                foreach ((uint first, uint count, uint tasks, uint padded, FillMethodRenderer2D owner) in _groups)
                {
                    var arguments = new ScanlineBatchArguments2D(_packets!, first, count, tasks, padded);
                    compute.SetArguments(in arguments);
                    compute.Dispatch(Math.Min(65535u, tasks), (tasks + 65534) / 65535);
                    owner.CoverageDispatches++;
                }
            }
            finally
            {
                compute.End();
            }

            foreach (CoverageWork item in _work)
            {
                CachedCoverage cached = item.Renderer._scanlineBatches[item.Batch].Coverage!;
                commands.Barrier(new BufferBarrierDesc<uint> { Buffer = cached.Buffer.SliceElements(0, cached.Buffer.Count), Before = write, After = read });
                cached.Used = cached.Recorded = true;
                cached.PrecomputedCommands = commands;
                item.Renderer._coverageWaveCommands = commands;
                item.Renderer.CoverageComputeBatches++;
            }

            _used = true;
        }

        internal void Reset()
        {
            for (int slot = _slots - 1; slot >= 0; slot--)
            {
                _table.ReleaseBuffer((uint)slot);
            }

            _slots = 0;
            _packets = null;
            _work.Clear();
            _groups.Clear();
            _count = 0;
        }

        private bool Compatible(CoverageWork item)
        {
            FillMethodRenderer2D renderer = item.Renderer;
            CachedCoverage? cached = renderer._scanlineBatches[item.Batch].Coverage;
            ArgumentTableBindingLimits limits = _device.Caps.ArgumentTableBindingLimits;
            return cached is { Ready: false, Layout.HasRasterData: true }
                && Valid(renderer._data!.SizeInBytes) && Valid((renderer._geometryData ?? renderer._data).SizeInBytes) && Valid(cached.Buffer.SizeInBytes)
                && Valid(_data.SizeInBytes);

            bool Valid(ulong bytes) => bytes <= limits.MaximumBufferRangeBytes && bytes % Math.Max(1u, limits.BufferRangeSizeAlignment) == 0;
        }
    }
}
