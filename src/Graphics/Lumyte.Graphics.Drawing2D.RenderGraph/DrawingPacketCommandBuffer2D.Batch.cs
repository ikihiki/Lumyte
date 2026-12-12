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

    private BatchFrame? AcquireBatch(RunPlan plan, Placement[] run, Admission admission, CancellationToken token)
    {
        if (!_allowBatch || _batchSuspended || _device!.Caps.ShaderTarget is not (ShaderTarget.Dxil or ShaderTarget.SpirV))
        {
            return null;
        }

        BatchRun? cached = _batch;
        if (!plan.BatchUnsupported && plan.Reused && run.Length is >= MinimumBatchPackets and <= MaximumBatchPackets
            && (cached is null || (!cached.Busy && run.Count(placement => !cached.Contains(placement.Packet)) >= MinimumBatchPackets)))
        {
            try
            {
                // Seed with the visible run in painter order, then keep prepared packets that may return.
                Packet[] known = plan.Packets.Concat(_packets.Values.Where(packet => packet.Pages.All(page => page.Analysis is not null))).Distinct().Take(MaximumBatchPackets).ToArray();
                var candidate = BatchRun.Create(this, known, token);
                if (candidate is null && known.Length != plan.Packets.Length)
                {
                    candidate = BatchRun.Create(this, plan.Packets, token);
                }

                if (candidate is not null)
                {
                    RetireBatch();
                    _batch = cached = candidate;
                }
                else
                {
                    plan.BatchUnsupported = true;
                }
            }
            catch (InvalidOperationException failure) when (GraphicsResidentBudget.IsExceeded(failure))
            {
                plan.BatchUnsupported = true;
            }
        }

        if (cached is null || (cached.Busy && !admission.Batches.Contains(cached))
            || !run.Any(placement => cached.Contains(placement.Packet)))
        {
            return null;
        }

        if (!cached.Busy)
        {
            cached.Begin();
            admission.Batches.Add(cached);
        }

        return cached.Append(run);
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

    private readonly record struct BatchDraw(Batch? Batch, uint First, uint Count, int PlacementIndex);

    private sealed record BatchFrame(BatchDraw[] Draws, DrawingPacketRange2D[] Streams, DrawingPacketQuadIndices2D Indices);

    private sealed class BatchRun(Batch[] draws, Dictionary<Packet, Batch> groups, DrawingPacketQuadIndices2D indices)
    {
        private const int MaximumDraws = 8;
        private bool _retired;

        internal bool Busy { get; private set; }

        internal static BatchRun? Create(DrawingPacketCommandBuffer2D owner, Packet[] packets, CancellationToken token)
        {
            long bytes = packets.Sum(packet => packet.Pages.Sum(page => (long)page.Count * 464)) + (packets.Length * 256L);
            if (bytes > MaximumBatchBytes)
            {
                return null;
            }

            ArgumentTableBindingLimits limits = owner._device!.Caps.ArgumentTableBindingLimits;
            var views = new HashSet<IGraphicsTextureView>(ReferenceEqualityComparer.Instance);
            var samplers = new HashSet<IGraphicsSampler>(ReferenceEqualityComparer.Instance);
            var ranges = new List<(int Start, int Count)>();
            int start = 0;
            for (int index = 0; index < packets.Length; index++)
            {
                Packet packet = packets[index];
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

            ranges.Add((start, packets.Length - start));
            var prepared = new List<Batch>(ranges.Count);
            var groups = new Dictionary<Packet, Batch>();
            DrawingPacketQuadIndices2D? indices = null;
            try
            {
                foreach ((int offset, int count) in ranges)
                {
                    if (Batch.Create(owner, packets.AsSpan(offset, count), token) is not { } draw)
                    {
                        return null;
                    }

                    prepared.Add(draw);
                    for (int index = offset; index < offset + count; index++)
                    {
                        groups.Add(packets[index], draw);
                    }
                }

                Batch[] draws = prepared.ToArray();
                indices = new(owner._device);
                return new(draws, groups, indices);
            }
            finally
            {
                if (indices is null)
                {
                    foreach (Batch draw in prepared)
                    {
                        draw.Dispose();
                    }
                }
            }
        }

        internal bool Contains(Packet packet) => groups.ContainsKey(packet);

        internal void Begin()
        {
            foreach (Batch draw in draws)
            {
                draw.Reset();
            }

            Busy = true;
        }

        internal BatchFrame? Append(Placement[] run)
        {
            var calls = new List<BatchDraw>();
            var streams = new HashSet<DrawingPacketRange2D>();
            for (int index = 0; index < run.Length; index++)
            {
                Placement placement = run[index];
                BatchDraw call;
                if (groups.TryGetValue(placement.Packet, out Batch? batch) && batch.TryAppend(placement, out uint first, out uint count))
                {
                    if (calls.Count != 0 && calls[^1].Batch == batch && calls[^1].First + calls[^1].Count == first)
                    {
                        calls[^1] = calls[^1] with { Count = calls[^1].Count + count };
                        continue;
                    }

                    call = new(batch, first, count, 0);
                    streams.UnionWith(batch.Streams);
                    streams.Add(indices);
                }
                else
                {
                    call = new(null, 0, 0, index);
                    foreach (Page page in placement.Packet.Pages)
                    {
                        streams.UnionWith(page.Streams);
                    }
                }

                calls.Add(call);
            }

            return streams.Contains(indices) ? new(calls.ToArray(), streams.ToArray(), indices) : null;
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
            indices.Dispose();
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
        private readonly DrawingPacketBatchBuffer2D<DistanceFieldRectangleReference2D> _references;
        private readonly DistanceFieldRectangleReference2D[] _referenceValues;
        private readonly (Packet? Packet, uint First)[] _previousReferences;
        private readonly Dictionary<Packet, (uint First, uint Count)> _ranges;
        private uint _usedReferences;
        private int _usedPlacements;
        private IGpuRef<DistanceFieldRectangleReference2D>? _referencesRef;
        private IGpuRef<DistanceFieldRectangleRecord2D>? _recordsRef;
        private IGpuRef<DistanceFieldBinding2D>? _bindingsRef;
        private IGpuRef<DistanceFieldRectanglePlacement2D>? _placementsRef;

        private Batch(DrawingPacketCommandBuffer2D owner, ReadOnlySpan<Packet> packets, DistanceFieldRectangleRecord2D[] records, Dictionary<Packet, (uint First, uint Count)> ranges, List<(IGraphicsTextureView View, IGraphicsSampler Sampler)> sources, ulong referenceCapacity, long bytes, CancellationToken token)
        {
            _ranges = ranges;
            _referenceValues = new DistanceFieldRectangleReference2D[checked((int)referenceCapacity)];
            _pipeline = owner._pipelineResources!.Pipeline(11);
            _values = new DistanceFieldRectanglePlacement2D[packets.Length];
            _previousReferences = new (Packet?, uint)[packets.Length];
            _table = new(owner._device!) { ReserveBudget = owner._storage.Reserve, ReturnBudget = owner._storage.Return };
            _budget = owner._storage.ReserveRecording(bytes);
            var streams = new List<DrawingPacketRange2D>(4);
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
                var recordBuffer = new DrawingPacketBatchBuffer2D<DistanceFieldRectangleRecord2D>(owner._device!, artifact, (ulong)records.Length, upload => upload.CopyFrom(records));
                streams.Add(recordBuffer);
                var bindingBuffer = new DrawingPacketBatchBuffer2D<DistanceFieldBinding2D>(owner._device!, artifact, (ulong)sources.Count, upload => upload.CopyFrom(bindingValues));
                streams.Add(bindingBuffer);
                _placements = new(owner._device!, artifact, (ulong)_values.Length, upload => upload.CopyFrom(_values.AsSpan(0, _usedPlacements)), () => (ulong)_usedPlacements);
                streams.Add(_placements);
                _references = new(owner._device!, artifact, referenceCapacity, upload => upload.CopyFrom(_referenceValues.AsSpan(0, (int)_usedReferences)), () => _usedReferences);
                streams.Add(_references);
                Register(_references, value => _referencesRef = value);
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

        internal DrawingPacketRange2D[] Streams { get; }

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

        internal static Batch? Create(DrawingPacketCommandBuffer2D owner, ReadOnlySpan<Packet> packets, CancellationToken token)
        {
            DeviceCaps caps = owner._device!.Caps;
            int recordCount = 0;
            foreach (Packet packet in packets)
            {
                recordCount = checked(recordCount + packet.Pages.Sum(page => (int)page.Count));
            }

            ulong referenceCapacity = (ulong)recordCount;
            while ((referenceCapacity * 8) % Math.Max(1, caps.ArgumentTableBindingLimits.BufferRangeSizeAlignment) != 0)
            {
                referenceCapacity++;
            }

            long bytes = 1024L + (recordCount * 432L) + ((long)referenceCapacity * 24L) + (packets.Length * 256L);
            if (bytes > MaximumBatchBytes || !FitsBuffer(caps, (ulong)recordCount * 144) || !FitsBuffer(caps, (ulong)packets.Length * 64) || !FitsBuffer(caps, referenceCapacity * 8))
            {
                return null;
            }

            var records = new DistanceFieldRectangleRecord2D[recordCount];
            var sources = new List<(IGraphicsTextureView View, IGraphicsSampler Sampler)>();
            var ids = new Dictionary<(IGraphicsTextureView View, IGraphicsSampler Sampler), int>(BindingComparer.Instance);
            var ranges = new Dictionary<Packet, (uint First, uint Count)>(packets.Length);
            int writeIndex = 0;
            for (int placement = 0; placement < packets.Length; placement++)
            {
                token.ThrowIfCancellationRequested();
                int first = writeIndex;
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
                        Vector4 inverse = record.InverseX;
                        inverse.W = BitConverter.Int32BitsToSingle(mapping[BitConverter.SingleToInt32Bits(inverse.W)]);
                        records[writeIndex++] = record with { InverseX = inverse };
                    }
                }

                ranges.Add(packets[placement], ((uint)first, (uint)(writeIndex - first)));
            }

            if (!FitsBuffer(caps, (ulong)sources.Count * 32) || !FitsBindings(caps.ArgumentTableBindingLimits, (uint)sources.Select(source => source.View).Distinct(ReferenceEqualityComparer.Instance).Count(), (uint)sources.Select(source => source.Sampler).Distinct(ReferenceEqualityComparer.Instance).Count()))
            {
                return null;
            }

            return new(owner, packets, records, ranges, sources, referenceCapacity, bytes + (sources.Count * 160L), token);
        }

        internal static bool FitsBindings(ArgumentTableBindingLimits limits, uint textureCount, uint samplerCount)
        {
            uint textures = Math.Max(limits.MinimumTextureBindings, textureCount);
            uint samplers = Math.Max(limits.MinimumSamplerBindings, samplerCount);
            return textures <= Math.Min(limits.TexturesPerDraw, limits.TextureSlots)
                && samplers <= Math.Min(limits.SamplersPerDraw, limits.SamplerSlots)
                && Math.Min(limits.BuffersPerDraw, limits.BufferSlots) >= 4
                && (limits.ReservedBindings + ((ulong)textures * limits.TextureBindingWeight) + ((ulong)samplers * limits.SamplerBindingWeight)
                    + (4UL * limits.BufferBindingWeight) + limits.ColorAttachmentBindingWeight) <= limits.CombinedBindings;
        }

        internal void Reset()
        {
            // A shorter frame can overwrite the earlier entries of an unused slot.
            Array.Clear(_previousReferences, _usedPlacements, _previousReferences.Length - _usedPlacements);
            _usedPlacements = 0;
            _usedReferences = 0;
        }

        internal bool TryAppend(Placement placement, out uint first, out uint count)
        {
            (uint record, uint length) = _ranges[placement.Packet];
            first = _usedReferences;
            count = length;
            if (length == 0 || _usedPlacements == _values.Length || length > _referenceValues.Length - _usedReferences)
            {
                return false;
            }

            Matrix3x2 forward = placement.Forward, clip = placement.Clip;
            Rect2D bounds = placement.Bounds;
            int slot = _usedPlacements++;
            var value = new DistanceFieldRectanglePlacement2D(
                new(forward.M11, forward.M12, forward.M21, forward.M22),
                new(forward.M31, forward.M32, clip.M31, clip.M32),
                new(clip.M11, clip.M12, clip.M21, clip.M22),
                new(bounds.X, bounds.Y, bounds.X + bounds.Width, bounds.Y + bounds.Height));
            if (_values[slot] != value)
            {
                _values[slot] = value;
                _placements.Resident = _placements.Recorded = false;
            }

            if (_previousReferences[slot] != (placement.Packet, first))
            {
                _previousReferences[slot] = (placement.Packet, first);
                for (uint index = 0; index < length; index++)
                {
                    _referenceValues[first + index] = new(record + index, (uint)slot);
                }

                _references.Resident = _references.Recorded = false;
            }

            _usedReferences += length;

            return true;
        }

        internal void Draw(IRenderEncoder encoder, DrawingTarget2D target, uint first, uint count)
        {
            encoder.SetPipeline(_pipeline);
            var arguments = new DistanceFieldRectangleBatch2D
            {
                Records = _recordsRef!,
                Bindings = _bindingsRef!,
                Placements = _placementsRef!,
                References = _referencesRef!,
                TargetSize = new(target.Description.Width, target.Description.Height),
                FirstReference = first,
            };
            _bindings.DrawIndexed(encoder, in arguments, 6, count);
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
