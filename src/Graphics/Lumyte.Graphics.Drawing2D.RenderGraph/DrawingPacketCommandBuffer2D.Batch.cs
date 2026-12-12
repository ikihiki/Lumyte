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

        if (_batch is { Empty: true, Busy: false })
        {
            RetireBatch();
        }

        BatchRun? cached = _batch;
        if (cached is { Busy: false } && !plan.Extended)
        {
            cached.Extend(plan.Packets);
            plan.Extended = true;
        }

        if (!plan.BatchUnsupported && run.Length is >= MinimumBatchPackets and <= MaximumBatchPackets
            && (cached is null || (plan.Reused && !cached.Busy && run.Count(placement => !cached.Contains(placement.Packet)) >= MinimumBatchPackets)))
        {
            try
            {
                // Seed with the visible run in painter order, then keep prepared packets that may return.
                Packet[] known = plan.Packets.Concat(_packets.Values.Where(packet => packet.Compact is not null)).Distinct().Take(MaximumBatchPackets).ToArray();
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
                TrimSparePages();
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

    private void PrepareCompactSource(Packet packet, DrawingRecordCompilation2D definition)
    {
        if (!_allowBatch || _batchSuspended || _device!.Caps.ShaderTarget is not (ShaderTarget.Dxil or ShaderTarget.SpirV)
            || packet.RecordCount == 0 || packet.RecordCount * 464L > MaximumBatchBytes)
        {
            return;
        }

        var pages = new CompactPage[packet.PageCount];
        long bytes = 128;
        for (int index = 0; index < pages.Length; index++)
        {
            if (DistanceFieldRectangleCompiler2D.Compile(definition.Pages[index]) is not { } compact)
            {
                return;
            }

            var bindings = new (IGraphicsTextureView, IGraphicsSampler)[compact.Bindings.Length];
            for (int slot = 0; slot < bindings.Length; slot++)
            {
                DistanceFieldBindingSource2D source = compact.Bindings[slot];
                SamplerDesc description = source.Sampler < 0 ? DrawingProgramLayout.Nearest : definition.Samplers[source.Sampler];
                bindings[slot] = (packet.Views[source.Texture], GetSampler(description));
            }

            pages[index] = new(compact.Records, bindings);
            bytes += 128L + ((long)compact.Records.Length * Unsafe.SizeOf<DistanceFieldRectangleRecord2D>()) + (bindings.Length * 16L);
        }

        try
        {
            packet.CompactBudget = _storage.ReserveRecording(bytes);
            packet.Compact = pages;
        }
        catch (InvalidOperationException failure) when (GraphicsResidentBudget.IsExceeded(failure))
        {
            // The ordinary path can still fit using previously allocated arena space.
        }
    }

    private void SuspendBatching()
    {
        _batchSuspended = true;
        RetireBatch();
        TrimSparePages();
        foreach (Packet packet in _packets.Values)
        {
            packet.ReleaseBatchSource();
        }
    }

    private void RetireBatch()
    {
        _batch?.Retire();
        _batch = null;
    }

    private readonly record struct BatchDraw(Batch? Batch, uint First, uint Count, int PlacementIndex, Vector2 Translation = default);

    private sealed record BatchFrame(BatchDraw[] Draws, HashSet<DrawingPacketRange2D> Streams, DrawingPacketQuadIndices2D Indices);

    private sealed record CompactPage(DistanceFieldRectangleRecord2D[] Records, (IGraphicsTextureView View, IGraphicsSampler Sampler)[] Bindings);

    private sealed class BatchRun(Batch[] draws, Dictionary<Packet, Batch> groups, DrawingPacketQuadIndices2D indices)
    {
        private const int MaximumDraws = 8;
        private bool _retired;
        private bool _trimmed;

        internal bool Busy { get; private set; }

        internal bool Empty => groups.Count == 0;

        internal static BatchRun? Create(DrawingPacketCommandBuffer2D owner, Packet[] packets, CancellationToken token)
        {
            long bytes = packets.Sum(packet => packet.RecordCount * 464L) + (packets.Length * 256L);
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
                indices = owner._quadIndices ??= new(owner._device);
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

        // A packet object identifies one generation of the source. Once the
        // admission retires, returning its interval invalidates that generation.
        internal void Remove(Packet packet)
        {
            if (!Busy && groups.Remove(packet, out Batch? batch))
            {
                batch.Remove(packet);
            }
        }

        internal void Extend(Packet[] packets)
        {
            if (groups.Count >= MaximumBatchPackets || packets.All(groups.ContainsKey))
            {
                return;
            }

            foreach (Batch draw in draws)
            {
                if (draw.Extend(packets, groups))
                {
                    _trimmed = false;
                }
            }
        }

        internal bool Contains(Packet packet) => groups.ContainsKey(packet);

        internal bool TrimPromotedPages()
        {
            if (_trimmed)
            {
                return false;
            }

            bool released = false;
            foreach (Packet packet in groups.Keys)
            {
                released |= packet.ReleasePages();
            }

            _trimmed = true;
            return released;
        }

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
            if (groups.TryGetValue(run[0].Packet, out Batch? retained) && retained.TryTranslate(run, out BatchDraw translated))
            {
                return new([translated], [.. retained.Streams, indices], indices);
            }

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
                }

                calls.Add(call);
            }

            return streams.Contains(indices) ? new(calls.ToArray(), streams, indices) : null;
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
            if (packet.Compact is not { } pages)
            {
                return false;
            }

            foreach (CompactPage page in pages)
            {
                foreach ((IGraphicsTextureView view, IGraphicsSampler sampler) in page.Bindings)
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
        private readonly DrawingPacketArena2D<DistanceFieldRectangleRecord2D>.Range _recordBuffer;
        private readonly DrawingPacketRanges2D _freeRecords;
        private readonly Dictionary<(IGraphicsTextureView View, IGraphicsSampler Sampler), int> _sourceIds;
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

        private Batch(DrawingPacketCommandBuffer2D owner, ReadOnlySpan<Packet> packets, DistanceFieldRectangleRecord2D[] records, Dictionary<Packet, (uint First, uint Count)> ranges, List<(IGraphicsTextureView View, IGraphicsSampler Sampler)> sources, ulong referenceCapacity, int placementCapacity, long bytes, CancellationToken token)
        {
            _ranges = ranges;
            _referenceValues = new DistanceFieldRectangleReference2D[checked((int)referenceCapacity)];
            _pipeline = owner._pipelineResources!.Pipeline(11);
            _values = new DistanceFieldRectanglePlacement2D[placementCapacity];
            _previousReferences = new (Packet?, uint)[placementCapacity];
            _freeRecords = new(referenceCapacity);
            _freeRecords.Rent((ulong)records.Length, 1);
            _sourceIds = new(sources.Count, BindingComparer.Instance);
            _table = new(owner._device!) { ReserveBudget = owner._storage.Reserve, ReturnBudget = owner._storage.Return };

            // The arenas account separately for immutable data, temporary arrays and staging.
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
                    _sourceIds.Add(sources[index], index);
                    _bindings.RegisterTexture(sources[index].View, value => bindingValues[slot] = bindingValues[slot] with { Texture = value });
                    _bindings.RegisterSampler(sources[index].Sampler, value => bindingValues[slot] = bindingValues[slot] with { Sampler = value });
                }

                ShaderArtifact artifact = _pipeline.Desc.FragmentShader!.Artifact;
                if (owner._rectangles is null)
                {
                    owner._arenas.Add(owner._rectangles = new(owner._device!, owner._storage, artifact, compact: true));
                    owner._arenas.Add(owner._rectangleBindings = new(owner._device!, owner._storage, artifact, compact: true));
                }

                _recordBuffer = owner._rectangles.Rent((ulong)records.Length, () => records, referenceCapacity);
                streams.Add(_recordBuffer);
                DrawingPacketArena2D<DistanceFieldBinding2D>.Range bindingBuffer = owner._rectangleBindings!.Rent((ulong)sources.Count, () => bindingValues);
                streams.Add(bindingBuffer);
                _placements = new(owner._device!, artifact, (ulong)_values.Length, upload => upload.CopyFrom(_values.AsSpan(0, _usedPlacements)), () => (ulong)_usedPlacements);
                streams.Add(_placements);
                _references = new(owner._device!, artifact, referenceCapacity, upload => upload.CopyFrom(_referenceValues.AsSpan(0, (int)_usedReferences)), () => _usedReferences);
                streams.Add(_references);
                Register(_references, value => _referencesRef = value);
                _bindings.RegisterBuffer(_recordBuffer.Data, value => _recordsRef = value);
                _bindings.RegisterBuffer(bindingBuffer.Data, value => _bindingsRef = value);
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
                recordCount = checked(recordCount + packet.RecordCount);
            }

            // Bound spare slots for newly visible content. A narrow device or a
            // large run can still use exact capacity without the optional slack.
            int placementCapacity = Math.Min(MaximumBatchPackets, packets.Length + Math.Max(1, packets.Length / 4));
            ulong referenceCapacity = (ulong)(recordCount + Math.Max(1, recordCount / 4));
            if (!FitsCapacity(caps, placementCapacity, referenceCapacity))
            {
                placementCapacity = packets.Length;
                referenceCapacity = (ulong)recordCount;
                while ((referenceCapacity * 8) % Math.Max(1, caps.ArgumentTableBindingLimits.BufferRangeSizeAlignment) != 0)
                {
                    referenceCapacity++;
                }

                if (!FitsCapacity(caps, placementCapacity, referenceCapacity))
                {
                    return null;
                }
            }

            long bytes = 1024L + ((long)referenceCapacity * 24L) + (placementCapacity * 256L);

            var records = new DistanceFieldRectangleRecord2D[recordCount];
            var sources = new List<(IGraphicsTextureView View, IGraphicsSampler Sampler)>();
            var ids = new Dictionary<(IGraphicsTextureView View, IGraphicsSampler Sampler), int>(BindingComparer.Instance);
            var ranges = new Dictionary<Packet, (uint First, uint Count)>(packets.Length);
            int writeIndex = 0;
            for (int placement = 0; placement < packets.Length; placement++)
            {
                token.ThrowIfCancellationRequested();
                int first = writeIndex;
                foreach (CompactPage compact in packets[placement].Compact!)
                {
                    int[] mapping = new int[compact.Bindings.Length];
                    for (int index = 0; index < mapping.Length; index++)
                    {
                        (IGraphicsTextureView View, IGraphicsSampler Sampler) source = compact.Bindings[index];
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

            return new(owner, packets, records, ranges, sources, referenceCapacity, placementCapacity, bytes + (sources.Count * 96L), token);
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

        internal void Remove(Packet packet)
        {
            if (_ranges.Remove(packet, out (uint First, uint Count) range))
            {
                _freeRecords.Return(range.First, range.Count);
            }
        }

        // Only extend a published table with sources it already owns. Stage one
        // contiguous write per group. Fragmented or incompatible additions can
        // take the ordinary path until the next full grouping.
        internal bool Extend(Packet[] packets, Dictionary<Packet, Batch> groups)
        {
            if (!_recordBuffer.Resident || _ranges.Count == _values.Length)
            {
                return false;
            }

            var additions = new List<Packet>();
            int records = 0;
            foreach (Packet packet in packets)
            {
                if (_ranges.Count + additions.Count >= _values.Length || groups.Count + additions.Count >= MaximumBatchPackets)
                {
                    break;
                }

                if (groups.ContainsKey(packet) || packet.Compact is not { } pages
                    || pages.Any(page => !page.Bindings.All(_sourceIds.ContainsKey)))
                {
                    continue;
                }

                additions.Add(packet);
                records += packet.RecordCount;
            }

            if (records == 0 || _freeRecords.Rent((ulong)records, 1) is not { } start)
            {
                return false;
            }

            bool staged = false;
            try
            {
                var values = new DistanceFieldRectangleRecord2D[records];
                int index = 0;
                foreach (Packet packet in additions)
                {
                    foreach (CompactPage page in packet.Compact!)
                    {
                        foreach (DistanceFieldRectangleRecord2D record in page.Records)
                        {
                            Vector4 inverse = record.InverseX;
                            int source = BitConverter.SingleToInt32Bits(inverse.W);
                            inverse.W = BitConverter.Int32BitsToSingle(_sourceIds[page.Bindings[source]]);
                            values[index++] = record with { InverseX = inverse };
                        }
                    }
                }

                _recordBuffer.Stage(start, (ulong)records, () => values);
                staged = true;
            }
            catch (InvalidOperationException failure) when (GraphicsResidentBudget.IsExceeded(failure))
            {
                return false;
            }
            finally
            {
                if (!staged)
                {
                    _freeRecords.Return(start, (ulong)records);
                }
            }

            uint first = (uint)start;
            foreach (Packet packet in additions)
            {
                _ranges.Add(packet, (first, (uint)packet.RecordCount));
                groups.Add(packet, this);
                first += (uint)packet.RecordCount;
            }

            return true;
        }

        internal void Reset()
        {
            // A shorter frame can overwrite the earlier entries of an unused slot.
            Array.Clear(_previousReferences, _usedPlacements, _previousReferences.Length - _usedPlacements);
            _usedPlacements = 0;
            _usedReferences = 0;
        }

        // Keep the published placement and visibility buffers intact when the entire
        // run moves by the same amount. Compare the actual rounded device coordinates:
        // large world offsets and fractional pans need an exact fallback.
        internal bool TryTranslate(ReadOnlySpan<Placement> run, out BatchDraw draw)
        {
            draw = default;
            if (_usedPlacements != 0 || !_placements.Resident || !_references.Resident
                || run.Length > _values.Length || _previousReferences[0].Packet != run[0].Packet)
            {
                return false;
            }

            Vector4 origin = _values[0].PlacementOffset;
            Vector2 delta = run[0].Forward.Translation - new Vector2(origin.X, origin.Y);
            uint references = 0;
            for (int index = 0; index < run.Length; index++)
            {
                ref readonly Placement placement = ref run[index];
                if (_previousReferences[index] != (placement.Packet, references))
                {
                    return false;
                }

                ref readonly DistanceFieldRectanglePlacement2D previous = ref _values[index];
                Vector4 offset = previous.PlacementOffset;
                if (offset.X + delta.X != placement.Forward.M31 || offset.Y + delta.Y != placement.Forward.M32
                    || previous with { PlacementOffset = new(placement.Forward.M31, placement.Forward.M32, offset.Z, offset.W) } != PlacementValue(placement))
                {
                    return false;
                }

                references += (uint)placement.Packet.RecordCount;
            }

            _usedPlacements = run.Length;
            _usedReferences = references;
            draw = new(this, 0, references, 0, delta);
            return true;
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

            int slot = _usedPlacements++;
            DistanceFieldRectanglePlacement2D value = PlacementValue(placement);

            // A dropped frame can leave an unwritten suffix in the CPU mirror.
            if (_previousReferences[slot].Packet is null || _values[slot] != value)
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

        internal void Draw(IRenderEncoder encoder, DrawingTarget2D target, uint first, uint count, Vector2 translation)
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
                Translation = new(translation, 0, 0),
            };
            _bindings.DrawIndexed(encoder, in arguments, 6, count);
        }

        private static DistanceFieldRectanglePlacement2D PlacementValue(in Placement placement)
        {
            Matrix3x2 forward = placement.Forward, clip = placement.Clip;
            Rect2D bounds = placement.Bounds;
            return new(
                new(forward.M11, forward.M12, forward.M21, forward.M22),
                new(forward.M31, forward.M32, clip.M31, clip.M32),
                new(clip.M11, clip.M12, clip.M21, clip.M22),
                new(bounds.X, bounds.Y, bounds.X + bounds.Width, bounds.Y + bounds.Height));
        }

        private static bool FitsCapacity(DeviceCaps caps, int placements, ulong records)
            => 1024L + ((long)records * 456L) + (placements * 256L) <= MaximumBatchBytes
               && FitsBuffer(caps, records * 144) && FitsBuffer(caps, (ulong)placements * 64) && FitsBuffer(caps, records * 8);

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
