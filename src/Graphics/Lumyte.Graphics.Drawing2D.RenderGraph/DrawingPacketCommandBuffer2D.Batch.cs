using System.Numerics;
using System.Runtime.CompilerServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed partial class DrawingPacketCommandBuffer2D
{
    private const int MinimumBatchPackets = 8;
    private const int MaximumBatchPackets = 1024;
    private const long MaximumBatchBytes = 8 * 1024 * 1024;

    private readonly bool _allowBatch = Environment.GetEnvironmentVariable("LUMYTE_PACKET_DRAW_MODE") is not ("Scalar" or "Page");
    private BatchRun? _batch;
    private bool _batchSuspended;
    private ulong _admissionNumber;

    private BatchRun? AcquireBatch(RunPlan plan, Placement[] run, Admission admission, CancellationToken token)
    {
        if (!_allowBatch || _batchSuspended || plan.BatchUnsupported || run.Length is < MinimumBatchPackets or > MaximumBatchPackets
            || _device!.Caps.ShaderTarget is not (ShaderTarget.Dxil or ShaderTarget.SpirV))
        {
            return null;
        }

        BatchRun? cached = _batch;
        if (cached is null || (!ReferenceEquals(cached.Plan, plan) && !cached.Plan.Matches(run)))
        {
            // Keep one stable run. A frame with transient visibility can use its original pages
            // without creating buffers and tables for every intermediate set of labels.
            if (!plan.Reused || (cached is not null && (cached.Busy || (_admissionNumber - cached.LastUse <= 2 && run.Length <= cached.Plan.Packets.Length))))
            {
                return null;
            }

            RetireBatch();
            try
            {
                _batch = BatchRun.Create(this, plan, token);
                if (_batch is null)
                {
                    plan.BatchUnsupported = true;
                    return null;
                }
            }
            catch (InvalidOperationException failure) when (GraphicsResidentBudget.IsExceeded(failure))
            {
                plan.BatchUnsupported = true;
                return null;
            }
        }

        BatchRun batch = _batch!;
        if (batch.Busy)
        {
            return null;
        }

        batch.Begin(run, _admissionNumber);
        admission.Batches.Add(batch);
        return batch;
    }

    private void DropPacketPlans(Packet packet)
    {
        if (_batch?.Plan.Packets.Contains(packet) == true)
        {
            RetireBatch();
        }

        ClearRunPlans();
    }

    private IDisposable? ReserveBatchSource(DrawingPageAnalysis2D page)
    {
        if (!_allowBatch || _batchSuspended || _device!.Caps.ShaderTarget is not (ShaderTarget.Dxil or ShaderTarget.SpirV))
        {
            return null;
        }

        long bytes = 256L + ((long)page.Records.Length * Unsafe.SizeOf<DrawRecord2D>())
            + ((page.Paints.Length + (long)page.Clips.Length) * Unsafe.SizeOf<DrawDirectoryEntry2D>())
            + ((long)page.Numeric.Length * Unsafe.SizeOf<Vector4>()) + ((long)page.Images.Length * Unsafe.SizeOf<ImagePaintData2D>())
            + (page.References.Length * 128L);
        try
        {
            return _storage.ReserveRecording(bytes);
        }
        catch (InvalidOperationException failure) when (GraphicsResidentBudget.IsExceeded(failure))
        {
            return null;
        }
    }

    private void SuspendBatching()
    {
        _batchSuspended = true;
        RetireBatch();
        foreach (Packet packet in _packets.Values)
        {
            foreach (Page page in packet.Pages)
            {
                page.ReleaseBatchSource();
            }
        }
    }

    private void RetireBatch()
    {
        _batch?.Retire();
        _batch = null;
    }

    private sealed class BatchRun(RunPlan plan, Batch[] draws)
    {
        private const int MaximumDraws = 8;
        private bool _retired;

        internal RunPlan Plan { get; } = plan;

        internal DrawingPacketRange2D[] Streams { get; } = draws.SelectMany(draw => draw.Streams).ToArray();

        internal int DrawCount => draws.Length;

        internal uint RecordCount { get; } = checked((uint)draws.Sum(draw => (long)draw.RecordCount));

        internal bool Busy { get; private set; }

        internal ulong LastUse { get; private set; }

        internal static BatchRun? Create(DrawingPacketCommandBuffer2D owner, RunPlan plan, CancellationToken token)
        {
            long bytes = plan.Packets.Sum(packet => packet.Pages.Sum(page => (long)page.Count * 432)) + (plan.Packets.Length * 256L) + (plan.Views.Length * 160L);
            if (bytes > MaximumBatchBytes)
            {
                return null;
            }

            ArgumentTableBindingLimits limits = owner._device!.Caps.ArgumentTableBindingLimits;
            var views = new HashSet<IGraphicsTextureView>(ReferenceEqualityComparer.Instance);
            var samplers = new HashSet<IGraphicsSampler>(ReferenceEqualityComparer.Instance);
            var ranges = new List<(int Start, int Count)>();
            int start = 0;
            for (int index = 0; index < plan.Packets.Length; index++)
            {
                Packet packet = plan.Packets[index];
                if (!AddBindings(packet, views, samplers, limits))
                {
                    if (index == start || ranges.Count >= MaximumDraws - 1)
                    {
                        return null;
                    }

                    ranges.Add((start, index - start));
                    start = index;
                    views.Clear();
                    samplers.Clear();
                    if (!AddBindings(packet, views, samplers, limits))
                    {
                        return null;
                    }
                }
            }

            ranges.Add((start, plan.Packets.Length - start));
            var prepared = new List<Batch>(ranges.Count);
            try
            {
                foreach ((int offset, int count) in ranges)
                {
                    if (Batch.Create(owner, plan.Packets.AsSpan(offset, count), offset, token) is not { } draw)
                    {
                        return null;
                    }

                    prepared.Add(draw);
                }

                return new(plan, prepared.ToArray());
            }
            finally
            {
                if (prepared.Count != ranges.Count)
                {
                    foreach (Batch draw in prepared)
                    {
                        draw.Dispose();
                    }
                }
            }
        }

        internal void Begin(Placement[] run, ulong admission)
        {
            foreach (Batch draw in draws)
            {
                draw.UpdatePlacements(run);
            }

            Busy = true;
            LastUse = admission;
        }

        internal void Draw(IRenderEncoder encoder, DrawingTarget2D target)
        {
            foreach (Batch draw in draws)
            {
                draw.Draw(encoder, target);
            }
        }

        internal void Release()
        {
            Busy = false;
            if (_retired)
            {
                DisposeDraws();
            }
        }

        internal void Retire()
        {
            _retired = true;
            if (!Busy)
            {
                DisposeDraws();
            }
        }

        private static bool AddBindings(Packet packet, HashSet<IGraphicsTextureView> views, HashSet<IGraphicsSampler> samplers, ArgumentTableBindingLimits limits)
        {
            foreach (Page page in packet.Pages)
            {
                if (page.BatchBindings is not { } bindings)
                {
                    return false;
                }

                foreach ((IGraphicsTextureView view, IGraphicsSampler sampler) in bindings.Values)
                {
                    views.Add(view);
                    samplers.Add(sampler);
                }
            }

            return Batch.FitsBindings(limits, (uint)views.Count, (uint)samplers.Count);
        }

        private void DisposeDraws()
        {
            foreach (Batch draw in draws)
            {
                draw.Dispose();
            }
        }
    }

    private sealed class Batch : IDisposable
    {
        private readonly IGraphicsPipeline _pipeline;
        private readonly IDisposable _images;
        private readonly IDisposable _pipelineLease;
        private readonly IDisposable _budget;
        private readonly ArgumentTablePlan _table;
        private readonly ShaderResources _bindings;
        private readonly DistanceFieldRectanglePlacement2D[] _values;
        private readonly DrawingPacketBatchBuffer2D<DistanceFieldRectanglePlacement2D> _placements;
        private IGpuRef<DistanceFieldRectangleRecord2D>? _recordsRef;
        private IGpuRef<DistanceFieldBinding2D>? _bindingsRef;
        private IGpuRef<DistanceFieldRectanglePlacement2D>? _placementsRef;

        private Batch(DrawingPacketCommandBuffer2D owner, ReadOnlySpan<Packet> packets, int start, DistanceFieldRectangleRecord2D[] records, List<(IGraphicsTextureView View, IGraphicsSampler Sampler)> sources, long bytes, CancellationToken token)
        {
            Start = start;
            RecordCount = checked((uint)records.Length);
            _pipeline = owner._pipelineResources!.Pipeline(11);
            _values = new DistanceFieldRectanglePlacement2D[packets.Length];
            _table = new(owner._device!) { ReserveBudget = owner._storage.Reserve, ReturnBudget = owner._storage.Return };
            _budget = owner._storage.ReserveRecording(bytes);
            var streams = new List<DrawingPacketRange2D>(3);
            IDisposable? images = null, pipelineLease = null;
            try
            {
                _pipelineLease = pipelineLease = owner._pipelineResources.Retain(owner._device!);
                _images = images = ImageResourceRegistry2D.Retain(packets.ToArray().Select(packet => packet.Key.Content));
                _bindings = _table.CreateShaderResources();
                _table.ConfigureExecution(_bindings, 1);
                var bindingValues = new DistanceFieldBinding2D[sources.Count];
                for (int index = 0; index < sources.Count; index++)
                {
                    int slot = index;
                    _bindings.RegisterTexture(sources[index].View, value => bindingValues[slot] = bindingValues[slot] with { Texture = value });
                    _bindings.RegisterSampler(sources[index].Sampler, value => bindingValues[slot] = bindingValues[slot] with { Sampler = value });
                }

                ShaderArtifact artifact = _pipeline.Desc.FragmentShader!.Artifact;
                var recordBuffer = new DrawingPacketBatchBuffer2D<DistanceFieldRectangleRecord2D>(owner._device!, artifact, RecordCount, upload => upload.CopyFrom(records));
                streams.Add(recordBuffer);
                var bindingBuffer = new DrawingPacketBatchBuffer2D<DistanceFieldBinding2D>(owner._device!, artifact, (ulong)sources.Count, upload => upload.CopyFrom(bindingValues));
                streams.Add(bindingBuffer);
                _placements = new(owner._device!, artifact, (ulong)_values.Length, upload => upload.CopyFrom(_values));
                streams.Add(_placements);
                Register(recordBuffer, value => _recordsRef = value);
                Register(bindingBuffer, value => _bindingsRef = value);
                Register(_placements, value => _placementsRef = value);
                _table.MaterializeResources([_bindings], token);
                Streams = streams.ToArray();
            }
            catch
            {
                _table.Dispose();
                foreach (DrawingPacketRange2D range in streams)
                {
                    range.Dispose();
                }

                images?.Dispose();
                pipelineLease?.Dispose();
                _budget.Dispose();
                throw;
            }
        }

        internal int Start { get; }

        internal DrawingPacketRange2D[] Streams { get; }

        internal uint RecordCount { get; }

        public void Dispose()
        {
            _table.Dispose();
            foreach (DrawingPacketRange2D range in Streams)
            {
                range.Dispose();
            }

            _images.Dispose();
            _pipelineLease.Dispose();
            _budget.Dispose();
        }

        internal static Batch? Create(DrawingPacketCommandBuffer2D owner, ReadOnlySpan<Packet> packets, int start, CancellationToken token)
        {
            DeviceCaps caps = owner._device!.Caps;
            int recordCount = 0;
            foreach (Packet packet in packets)
            {
                recordCount = checked(recordCount + packet.Pages.Sum(page => (int)page.Count));
            }

            long bytes = 1024L + (recordCount * 432L) + (packets.Length * 256L);
            if (bytes > MaximumBatchBytes || !FitsBuffer(caps, (ulong)recordCount * 144) || !FitsBuffer(caps, (ulong)packets.Length * 64))
            {
                return null;
            }

            var records = new DistanceFieldRectangleRecord2D[recordCount];
            var sources = new List<(IGraphicsTextureView View, IGraphicsSampler Sampler)>();
            var ids = new Dictionary<(IGraphicsTextureView View, IGraphicsSampler Sampler), int>(BindingComparer.Instance);
            int writeIndex = 0;
            for (int placement = 0; placement < packets.Length; placement++)
            {
                token.ThrowIfCancellationRequested();
                foreach (Page page in packets[placement].Pages)
                {
                    if (page.Analysis is not { } analysis || DistanceFieldRectangleCompiler2D.Compile(analysis) is not { } compact)
                    {
                        return null;
                    }

                    int[] mapping = new int[compact.Bindings.Length];
                    for (int index = 0; index < mapping.Length; index++)
                    {
                        (IGraphicsTextureView View, IGraphicsSampler Sampler) source = page.BatchBindings![compact.Bindings[index]];
                        if (!ids.TryGetValue(source, out int slot))
                        {
                            slot = sources.Count;
                            ids.Add(source, slot);
                            sources.Add(source);
                        }

                        mapping[index] = slot;
                    }

                    foreach (DistanceFieldRectangleRecord2D record in compact.Records)
                    {
                        Vector4 inverse = record.InverseX, image = record.ImageInverseX;
                        inverse.W = BitConverter.Int32BitsToSingle(mapping[BitConverter.SingleToInt32Bits(inverse.W)]);
                        image.W = BitConverter.Int32BitsToSingle(placement);
                        records[writeIndex++] = record with { InverseX = inverse, ImageInverseX = image };
                    }
                }
            }

            if (!FitsBuffer(caps, (ulong)sources.Count * 32) || !FitsBindings(caps.ArgumentTableBindingLimits, (uint)sources.Select(source => source.View).Distinct(ReferenceEqualityComparer.Instance).Count(), (uint)sources.Select(source => source.Sampler).Distinct(ReferenceEqualityComparer.Instance).Count()))
            {
                return null;
            }

            return new(owner, packets, start, records, sources, bytes + (sources.Count * 160L), token);
        }

        internal static bool FitsBindings(ArgumentTableBindingLimits limits, uint textureCount, uint samplerCount)
        {
            uint textures = Math.Max(limits.MinimumTextureBindings, textureCount);
            uint samplers = Math.Max(limits.MinimumSamplerBindings, samplerCount);
            return textures <= Math.Min(limits.TexturesPerDraw, limits.TextureSlots)
                && samplers <= Math.Min(limits.SamplersPerDraw, limits.SamplerSlots)
                && Math.Min(limits.BuffersPerDraw, limits.BufferSlots) >= 3
                && (limits.ReservedBindings + ((ulong)textures * limits.TextureBindingWeight) + ((ulong)samplers * limits.SamplerBindingWeight)
                    + (3UL * limits.BufferBindingWeight) + limits.ColorAttachmentBindingWeight) <= limits.CombinedBindings;
        }

        internal void UpdatePlacements(Placement[] run)
        {
            bool changed = false;
            for (int index = 0; index < _values.Length; index++)
            {
                Placement placement = run[Start + index];
                Matrix3x2 forward = placement.Forward, clip = placement.Clip;
                Rect2D bounds = placement.Bounds;
                var value = new DistanceFieldRectanglePlacement2D(
                    new(forward.M11, forward.M12, forward.M21, forward.M22),
                    new(forward.M31, forward.M32, clip.M31, clip.M32),
                    new(clip.M11, clip.M12, clip.M21, clip.M22),
                    new(bounds.X, bounds.Y, bounds.X + bounds.Width, bounds.Y + bounds.Height));
                changed |= _values[index] != value;
                _values[index] = value;
            }

            if (changed)
            {
                _placements.Resident = false;
                _placements.Recorded = false;
            }
        }

        internal void Draw(IRenderEncoder encoder, DrawingTarget2D target)
        {
            encoder.SetPipeline(_pipeline);
            var arguments = new DistanceFieldRectangleBatch2D
            {
                Records = _recordsRef!,
                Bindings = _bindingsRef!,
                Placements = _placementsRef!,
                TargetSize = new(target.Description.Width, target.Description.Height, 0, 0),
            };
            _bindings.Draw(encoder, in arguments, 6, RecordCount);
        }

        private static bool FitsBuffer(DeviceCaps caps, ulong bytes)
        {
            ArgumentTableBindingLimits limits = caps.ArgumentTableBindingLimits;
            ulong maximum = Math.Min(caps.MaxBufferSize, Math.Min(caps.MaxStorageBufferBindingSize, limits.MaximumBufferRangeBytes));
            return bytes != 0 && bytes <= maximum && bytes % Math.Max(1, limits.BufferRangeSizeAlignment) == 0;
        }

        private void Register<T>(DrawingPacketBatchBuffer2D<T> buffer, Action<IGpuRef<T>> bind)
            where T : struct, IShaderArguments
            => _bindings.RegisterBuffer(buffer.Data.SliceElements(0, buffer.Data.Count), bind);

        private sealed class BindingComparer : IEqualityComparer<(IGraphicsTextureView View, IGraphicsSampler Sampler)>
        {
            internal static BindingComparer Instance { get; } = new();

            public bool Equals((IGraphicsTextureView View, IGraphicsSampler Sampler) x, (IGraphicsTextureView View, IGraphicsSampler Sampler) y)
                => ReferenceEquals(x.View, y.View) && ReferenceEquals(x.Sampler, y.Sampler);

            public int GetHashCode((IGraphicsTextureView View, IGraphicsSampler Sampler) value)
                => HashCode.Combine(RuntimeHelpers.GetHashCode(value.View), RuntimeHelpers.GetHashCode(value.Sampler));
        }
    }
}
