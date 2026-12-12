using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed partial class DrawingPacketCommandBuffer2D
{
    private const int MaximumCohortPages = 256;

    // Cross-page batching remains opt-in until its graph preparation cost improves Map frame time.
    private readonly bool _batchDraw = Environment.GetEnvironmentVariable("LUMYTE_PACKET_DRAW_MODE") == "Batch";
    private readonly long _maximumBatchBytes = maximumBatchBytes ?? BatchByteLimit();
    private readonly List<BatchCohort> _cohorts = [];
    private long _batchBytes;

    internal int CachedBatchCohorts => _cohorts.Count;

    internal int CachedCompactBatchCohorts => _cohorts.Count(cohort => cohort.IsCompact);

    internal long RetainedBatchBytes => _batchBytes;

    internal long BatchBuildCount { get; private set; }

    private static long BatchByteLimit() => long.TryParse(Environment.GetEnvironmentVariable("LUMYTE_PACKET_BATCH_BYTES"), out long bytes) && bytes >= 0 ? bytes : 32L * 1024 * 1024;

    private static DrawRangeArguments2D<DrawImageMetadata2D> PageArguments(Page page, Placement placement, DrawingTarget2D target, IGpuRef<DrawRecord2D> records, IGpuRef<DrawImageMetadata2D> metadata, uint end = 0)
    {
        Matrix3x2 forward = placement.Forward, clip = placement.Clip;
        Rect2D bounds = placement.Bounds;
        return new(records, metadata, end, page.Count, new(target.Description.Width, target.Description.Height), target.PixelOrigin, 0, 2)
        {
            PlacementLinear = new(forward.M11, forward.M12, forward.M21, forward.M22),
            PlacementOffset = new(forward.M31, forward.M32, clip.M31, clip.M32),
            ViewportLinear = new(clip.M11, clip.M12, clip.M21, clip.M22),
            ViewportBounds = new(bounds.X, bounds.Y, bounds.X + bounds.Width, bounds.Y + bounds.Height),
        };
    }

    private static bool FitsBatch(IReadOnlyList<Page> pages, Page candidate, DeviceCaps caps)
    {
        if (pages.Count >= MaximumCohortPages)
        {
            return false;
        }

        bool compact = candidate.Source!.CompactRecords is not null;
        if (pages.Count != 0 && (pages[0].Source!.CompactRecords is not null) != compact)
        {
            return false;
        }

        ArgumentTableBindingLimits limits = caps.ArgumentTableBindingLimits;
        BatchBinding[] sources = pages.Append(candidate).SelectMany(page => page.Source!.Bindings).ToArray();
        uint textures = (uint)sources.Select(source => source.View).Distinct().Count();
        uint samplers = (uint)sources.Select(source => source.Sampler).Distinct().Count();
        uint buffers = compact ? 3u : checked((((uint)pages.Count + 1) * 5) + 1);
        uint t = Math.Max(textures, limits.MinimumTextureBindings), s = Math.Max(samplers, limits.MinimumSamplerBindings);
        ulong combined = ((ulong)t * limits.TextureBindingWeight) + ((ulong)s * limits.SamplerBindingWeight)
            + ((ulong)buffers * limits.BufferBindingWeight) + limits.ReservedBindings + limits.ColorAttachmentBindingWeight;
        return textures <= limits.TextureSlots && samplers <= limits.SamplerSlots && buffers <= limits.BufferSlots
            && t <= limits.TexturesPerDraw && s <= limits.SamplersPerDraw && buffers <= limits.BuffersPerDraw && combined <= limits.CombinedBindings;
    }

    private Packet? GetPacketWithBatchEviction(DrawingSceneEntry2D entry, DrawingTarget2D target, DrawingPipelineResources2D resources, DeviceCaps caps, CancellationToken token)
    {
        try
        {
            return GetPacket(entry, target, resources, caps, token);
        }
        catch (InvalidOperationException failure) when (GraphicsResidentBudget.IsExceeded(failure) && EvictUnusedBatchResources())
        {
            return GetPacket(entry, target, resources, caps, token);
        }
    }

    private void ReserveBatch(long bytes)
    {
        if (bytes > _maximumBatchBytes - _batchBytes)
        {
            throw new BatchUnavailableException();
        }

        try
        {
            _storage.Reserve(bytes);
        }
        catch (InvalidOperationException failure) when (GraphicsResidentBudget.IsExceeded(failure))
        {
            throw new BatchUnavailableException();
        }

        _batchBytes += bytes;
    }

    private void ReturnBatch(long bytes)
    {
        _storage.Return(bytes);
        _batchBytes -= bytes;
    }

    private BatchSource? CreateBatchSource(DrawingPageAnalysis2D page, DrawingRecordCompilation2D definition, List<IGraphicsTextureView> views)
    {
        if (!_batchDraw || _maximumBatchBytes == 0 || _device!.Caps.ShaderTarget is not (ShaderTarget.SpirV or ShaderTarget.Dxil))
        {
            return null;
        }

        DistanceFieldRectanglePage2D? compact = _compactDistanceFields ? DistanceFieldRectangleCompiler2D.Compile(page) : null;
        long bytes = compact is null
            ? checked(128L + (page.Images.Length * 160L) + (page.References.Length * 40L))
            : checked(128L + (compact.Records.Length * 144L) + (compact.Bindings.Length * 40L));
        try
        {
            ReserveBatch(bytes);
        }
        catch (BatchUnavailableException)
        {
            return null;
        }

        try
        {
            BatchBinding[] bindings = compact is null
                ? page.References.Select(reference => new BatchBinding(
                    reference.Descriptor,
                    views[reference.Texture],
                    _samplers[reference.Sampler < 0 ? DrawingProgramLayout.Nearest : definition.Samplers[reference.Sampler]])).ToArray()
                : compact.Bindings.Select((reference, index) => new BatchBinding(
                    index,
                    views[reference.Texture],
                    _samplers[reference.Sampler < 0 ? DrawingProgramLayout.Nearest : definition.Samplers[reference.Sampler]])).ToArray();
            return new(this, compact is null ? page.Images : [], bindings, bytes, compact?.Records);
        }
        catch
        {
            ReturnBatch(bytes);
            throw;
        }
    }

    private void EnsureBatchCohorts(Placement[] run, DrawingPipelineResources2D resources, CancellationToken token)
    {
        if (!_batchDraw || _recorded is not null)
        {
            return;
        }

        var pending = new List<Page>();
        foreach (Page page in run.SelectMany(placement => placement.Packet.Pages).Distinct().Where(page => page.Source is not null && page.Cohort is null && !page.BatchRejected))
        {
            token.ThrowIfCancellationRequested();
            if (!FitsBatch(pending, page, _device!.Caps))
            {
                Flush();
            }

            if (FitsBatch(pending, page, _device!.Caps))
            {
                pending.Add(page);
            }
            else
            {
                page.BatchRejected = true;
            }
        }

        Flush();

        void Flush()
        {
            if (pending.Count > 1)
            {
                try
                {
                    long previousBytes = _batchBytes;
                    int mode = pending[0].Source!.CompactRecords is not null ? 12 : 11;
                    var cohort = new BatchCohort(this, pending.ToArray(), resources.Pipeline(mode), token);
                    _cohorts.Add(cohort);
                    foreach (Page page in pending)
                    {
                        page.Cohort = cohort;
                    }

                    BatchBuildCount++;
                    if (GraphicsAllocationProfiling.Log.IsEnabled())
                    {
                        GraphicsAllocationProfiling.Log.PacketBatchCreated(pending.Count, pending.Sum(page => (int)page.Count), _batchBytes - previousBytes);
                        if (cohort.IsCompact)
                        {
                            GraphicsAllocationProfiling.Log.PacketCompactBatchCreated(pending.Count, pending.Sum(page => (int)page.Count), _batchBytes - previousBytes);
                        }
                    }
                }
                catch (Exception failure) when (failure is BatchUnavailableException or NotSupportedException)
                {
                    foreach (Page page in pending)
                    {
                        page.BatchRejected = true;
                    }
                }
            }

            pending.Clear();
        }
    }

    private List<PacketDraw> PreparePacketDraws(Placement[] run, DrawingTarget2D target)
    {
        var draws = new List<PacketDraw>();
        BatchCohort? current = null;
        uint first = 0, count = 0, records = 0;
        foreach (Placement placement in run)
        {
            foreach (Page page in placement.Packet.Pages)
            {
                BatchCohort? cohort = _recorded is null ? page.Cohort : null;
                if (!ReferenceEquals(current, cohort) || cohort is null || !cohort.CanAppend)
                {
                    Flush();
                }

                if (cohort is not null && cohort.CanAppend)
                {
                    if (current is null)
                    {
                        current = cohort;
                        first = (uint)cohort.Count;
                    }

                    records = checked(records + page.Count);
                    cohort.Append(page, placement, target, records);
                    count++;
                }
                else
                {
                    draws.Add(new(null, page, placement, 0, 1, page.Count));
                }
            }
        }

        Flush();
        return draws;

        void Flush()
        {
            if (current is not null)
            {
                draws.Add(new(current, null, default, first, count, records));
                current = null;
                count = records = 0;
            }
        }
    }

    private void ReleaseCohort(BatchCohort cohort)
    {
        cohort.Detach();
        _cohorts.Remove(cohort);
        if (_admission is { } admission && admission.Cohorts.Contains(cohort))
        {
            admission.RetiredCohorts.Add(cohort);
        }
        else
        {
            cohort.Dispose();
        }
    }

    private void ReleasePacket(Packet packet)
    {
        foreach (BatchCohort cohort in packet.Pages.Select(page => page.Cohort).OfType<BatchCohort>().Distinct().ToArray())
        {
            ReleaseCohort(cohort);
        }

        if (_admission is { } admission && packet.Pages.Any(admission.UsedPages.Contains))
        {
            admission.RetiredPackets.Add(packet);
        }
        else
        {
            packet.Dispose();
        }
    }

    private void ReleaseArenaResource(IDisposable resource)
    {
        if (_admission is { UsedPages.Count: > 0 } admission)
        {
            admission.RetiredArenaResources.Add(resource);
        }
        else
        {
            resource.Dispose();
        }
    }

    private bool EvictUnusedBatchResources()
    {
        long previous = _batchBytes;
        foreach (BatchCohort cohort in _cohorts.Where(cohort => _admission is null || !_admission.Cohorts.Contains(cohort)).ToArray())
        {
            cohort.Dispose();
            _cohorts.Remove(cohort);
        }

        foreach (Page page in _packets.Values.SelectMany(packet => packet.Pages).Where(page => page.Cohort is null))
        {
            page.Source?.Dispose();
            page.Source = null;
        }

        return _batchBytes != previous;
    }

    private readonly record struct BatchBinding(int Descriptor, IGraphicsTextureView View, IGraphicsSampler Sampler);

    private readonly record struct PacketDraw(BatchCohort? Cohort, Page? Page, Placement Placement, uint First, uint Count, uint Records);

    private sealed class BatchUnavailableException : Exception
    {
    }

    private sealed class BatchSource(DrawingPacketCommandBuffer2D owner, ImagePaintData2D[] images, BatchBinding[] bindings, long bytes, DistanceFieldRectangleRecord2D[]? compactRecords) : IDisposable
    {
        private bool _disposed;

        internal ImagePaintData2D[] Images { get; } = images;

        internal DistanceFieldRectangleRecord2D[]? CompactRecords { get; } = compactRecords;

        internal BatchBinding[] Bindings { get; } = bindings;

        public void Dispose()
        {
            if (!_disposed)
            {
                owner.ReturnBatch(bytes);
                _disposed = true;
            }
        }
    }

    private sealed class BatchCohort : IDisposable
    {
        private readonly DrawingPacketCommandBuffer2D _owner;
        private readonly ArgumentTablePlan? _plan;
        private readonly CompactBatchResources? _compact;
        private readonly Dictionary<Page, Binding> _bindings = [];
        private readonly DrawRangeArguments2D<DrawImageMetadata2D>[] _values = [];
        private readonly List<DrawingPacketRange2D> _owned = [];
        private readonly long _bytes;
        private DrawingPacketBatchBuffer2D<DrawRangeArguments2D<DrawImageMetadata2D>>? _placements;
        private IGpuRef<DrawRangeArguments2D<DrawImageMetadata2D>>? _placementReference;
        private int _count;
        private bool _disposed;

        internal BatchCohort(DrawingPacketCommandBuffer2D owner, Page[] pages, IGraphicsPipeline pipeline, CancellationToken token)
        {
            _owner = owner;
            Pages = pages;
            Pipeline = pipeline;
            Views = pages.SelectMany(page => page.Source!.Bindings).Select(binding => binding.View).Distinct().ToArray();
            if (pages[0].Source!.CompactRecords is not null)
            {
                _compact = new(owner, pages, pipeline.Desc.FragmentShader!.Artifact, token);
                Bindings = _compact.Bindings;
                SourceStreams = [];
                return;
            }

            _values = new DrawRangeArguments2D<DrawImageMetadata2D>[pages.Length];
            SourceStreams = pages.SelectMany(page => new DrawingPacketRange2D[] { page.RecordRange, page.PaintRange, page.NumericRange }).Distinct().ToArray();
            _plan = new(owner._device!) { ReserveBudget = owner.ReserveBatch, ReturnBudget = owner.ReturnBatch };
            Bindings = _plan.CreateShaderResources();
            _plan.ConfigureExecution(Bindings, 1);
            DeviceCaps caps = owner._device!.Caps;
            ulong alignment = Math.Max(caps.StorageBufferOffsetAlignment, caps.ArgumentTableBindingLimits.BufferRangeAlignment);
            ulong imageStep = AlignmentElements(alignment, 128), metadataStep = AlignmentElements(alignment, 64);
            ulong imageCount = 0;
            foreach (Page page in pages)
            {
                imageCount = RoundUp(imageCount, imageStep);
                var binding = new Binding { ImageOffset = imageCount, ImageValues = (ImagePaintData2D[])page.Source!.Images.Clone() };
                _bindings.Add(page, binding);
                imageCount += (ulong)binding.ImageValues.Length;
            }

            ulong metadataCount = (((ulong)pages.Length - 1) * metadataStep) + 1;
            ulong placementCount = (ulong)pages.Length;
            ValidateCapacity(caps, imageCount, 128);
            ValidateCapacity(caps, metadataCount, 64);
            ValidateCapacity(caps, placementCount, 128);
            _bytes = checked(1024L + (long)(((imageCount * 128) + (metadataCount * 64) + (placementCount * 128)) * 2)
                + (pages.Length * 320L) + pages.Sum(page => page.Source!.Images.Length * 160L));
            owner.ReserveBatch(_bytes);
            try
            {
                ShaderArtifact artifact = pipeline.Desc.FragmentShader!.Artifact;
                var images = new DrawingPacketBatchBuffer2D<ImagePaintData2D>(owner._device, artifact, imageCount, upload =>
                {
                    foreach (Binding binding in _bindings.Values)
                    {
                        upload.CopyFrom(binding.ImageValues, binding.ImageOffset);
                    }
                });
                _owned.Add(images);
                var metadata = new DrawingPacketBatchBuffer2D<DrawImageMetadata2D>(owner._device, artifact, metadataCount, upload =>
                {
                    for (int index = 0; index < Pages.Length; index++)
                    {
                        Binding binding = _bindings[Pages[index]];
                        upload.CopyFrom([new(binding.Paints!, binding.Paints!, binding.Numeric!, binding.Images!)], (ulong)index * metadataStep);
                    }
                });
                _owned.Add(metadata);
                _placements = new(owner._device, artifact, placementCount, upload => upload.CopyFrom(_values.AsSpan(0, Count)));
                _owned.Add(_placements);
                Bindings.RegisterBuffer(_placements.Data.SliceElements(0, placementCount), value => _placementReference = value);
                for (int index = 0; index < pages.Length; index++)
                {
                    token.ThrowIfCancellationRequested();
                    Page page = pages[index];
                    Binding binding = _bindings[page];
                    Bindings.RegisterBuffer(page.RecordRange.Data, value => binding.Records = value);
                    Bindings.RegisterBuffer(page.PaintRange.Data, value => binding.Paints = value);
                    Bindings.RegisterBuffer(page.NumericRange.Data, value => binding.Numeric = value);
                    Bindings.RegisterBuffer(images.Data.SliceElements(binding.ImageOffset, (ulong)binding.ImageValues.Length), value => binding.Images = value);
                    Bindings.RegisterBuffer(metadata.Data.SliceElements((ulong)index * metadataStep, 1), value => binding.Metadata = value);
                    foreach (BatchBinding source in page.Source!.Bindings)
                    {
                        int descriptor = source.Descriptor;
                        Bindings.RegisterTexture(source.View, value => binding.ImageValues[descriptor] = binding.ImageValues[descriptor] with { Texture = value });
                        Bindings.RegisterSampler(source.Sampler, value => binding.ImageValues[descriptor] = binding.ImageValues[descriptor] with { Sampler = value });
                    }
                }

                _plan.MaterializeResources([Bindings], token);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal Page[] Pages { get; }

        internal IGraphicsPipeline Pipeline { get; }

        internal ShaderResources Bindings { get; }

        internal IGraphicsTextureView[] Views { get; }

        internal DrawingPacketRange2D[] SourceStreams { get; }

        internal IEnumerable<DrawingPacketRange2D> Streams => _compact?.Streams ?? _owned;

        internal bool IsCompact => _compact is not null;

        internal int Count => _compact?.Count ?? _count;

        internal bool CanAppend => _compact?.CanAppend ?? Count < _values.Length;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _compact?.Dispose();
            _plan?.Dispose();
            foreach (DrawingPacketRange2D buffer in _owned)
            {
                buffer.Dispose();
            }

            Detach();
            if (_compact is null)
            {
                _owner.ReturnBatch(_bytes);
            }

            _disposed = true;
        }

        internal void Detach()
        {
            foreach (Page page in Pages)
            {
                if (ReferenceEquals(page.Cohort, this))
                {
                    page.Cohort = null;
                }
            }
        }

        internal void Begin()
        {
            if (_compact is { } compact)
            {
                compact.Begin();
                return;
            }

            _count = 0;
            _placements!.Resident = false;
            _placements.Recorded = false;
        }

        internal void Append(Page page, Placement placement, DrawingTarget2D target, uint end)
        {
            if (_compact is { } compact)
            {
                compact.Append(page, placement, target, end);
                return;
            }

            Binding binding = _bindings[page];
            _values[_count++] = PageArguments(page, placement, target, binding.Records!, binding.Metadata!, end);
        }

        internal void Draw(IRenderEncoder encoder, PacketDraw draw)
        {
            encoder.SetPipeline(Pipeline);
            if (_compact is { } compact)
            {
                compact.Draw(encoder, draw);
                return;
            }

            var arguments = new DrawPacketBatchArguments2D(_placementReference!, draw.First, draw.Count, draw.Records);
            Bindings.Draw(encoder, in arguments, 6, draw.Records);
        }

        private static ulong RoundUp(ulong value, ulong multiple) => ((value + multiple - 1) / multiple) * multiple;

        private static ulong AlignmentElements(ulong alignment, ulong stride)
        {
            ulong first = Math.Max(1, alignment), second = stride;
            while (second != 0)
            {
                (first, second) = (second, first % second);
            }

            return Math.Max(1, alignment) / first;
        }

        private static void ValidateCapacity(DeviceCaps caps, ulong count, ulong stride)
        {
            if (count == 0 || count > uint.MaxValue || count > caps.MaxBufferSize / stride)
            {
                throw new NotSupportedException("A packet cohort exceeds the device buffer capacity.");
            }
        }

        private sealed class Binding
        {
            internal ulong ImageOffset { get; init; }

            internal required ImagePaintData2D[] ImageValues { get; init; }

            internal IGpuRef<DrawRecord2D>? Records { get; set; }

            internal IGpuRef<DrawDirectoryEntry2D>? Paints { get; set; }

            internal IGpuRef<Vector4>? Numeric { get; set; }

            internal IGpuRef<ImagePaintData2D>? Images { get; set; }

            internal IGpuRef<DrawImageMetadata2D>? Metadata { get; set; }
        }
    }
}
