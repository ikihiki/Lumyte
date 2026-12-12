using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

// Immutable packet data lives in shared GPU pages; the frame carries only ordered references and placement.
internal sealed partial class DrawingPacketCommandBuffer2D(GraphicsRendererStorage owner, DrawingComponentPolicy2D policy) : IDrawingSceneComponentState2D
{
    private readonly GraphicsRendererStorage _storage = owner;
    private readonly bool _scalarDraw = Environment.GetEnvironmentVariable("LUMYTE_PACKET_DRAW_MODE") == "Scalar";
    private readonly IDrawingSceneComponentState2D _fallback = policy.Fallback.CreateSceneState(owner, policy);
    private readonly Dictionary<DrawingNodeId2D, Packet> _packets = [];
    private readonly List<IDisposable> _arenas = [];
    private readonly Dictionary<Packet, RunPlan> _runPlans = [];
    private readonly Dictionary<SamplerDesc, IGraphicsSampler> _samplers = [];
    private DrawingPipelineResources2D? _pipelineResources;
    private IDisposable? _resourceLease;
    private DrawingPacketArena2D<DrawRecord2D>? _records;
    private DrawingPacketArena2D<DrawDirectoryEntry2D>? _paints;
    private DrawingPacketNumericArena2D? _numeric;
    private DrawingPacketArena2D<ImagePaintData2D>? _images;
    private DrawingPacketArena2D<DrawImageMetadata2D>? _metadata;
    private IGraphicDevice? _device;
    private DrawingScene2D? _scene;
    private Admission? _admission;
    private IGraphicsCommandBuffer? _recorded;
    private ulong _fallbackRevision;
    private long _runPlanBytes;

    internal int CachedPackets => _packets.Count;

    internal int CachedRunPlans => _runPlans.Count;

    internal long CachedRunPlanBytes => _runPlanBytes;

    internal long CompilationCount { get; private set; }

    internal long RunPlanBuildCount { get; private set; }

    internal long RunPlanReuseCount { get; private set; }

    public void Dispose()
    {
        Clear();
        _fallback.Dispose();
    }

    public void Recorded(IGraphicsCommandBuffer commands)
    {
        _recorded = commands;
        _fallback.Recorded(commands);
    }

    public bool Complete(IGraphicsCommandBuffer commands)
    {
        if (!ReferenceEquals(commands, _recorded))
        {
            return false;
        }

        _fallback.Complete(commands);
        if (_admission is { } admission)
        {
            foreach (DrawingPacketRange2D range in admission.Uploads.Keys)
            {
                range.Complete();
            }

            admission.ReleaseBatches();
        }

        _recorded = null;
        return true;
    }

    public void Append(GraphicsPipelineBuilder builder, DrawingComponentScene2D source, DrawingTarget2D target, DrawingPipelineResources2D resources, DeviceCaps caps, CancellationToken token, Predicate<DrawingSceneEntry2D>? select = null)
    {
        if (!ReferenceEquals(_scene, source.Scene))
        {
            Clear();
            _scene = source.Scene;
        }

        Initialize(builder.Device!, resources);
        if (_admission is null || !_admission.Builder.TryGetTarget(out GraphicsPipelineBuilder? previous) || !ReferenceEquals(previous, builder))
        {
            _admission = new(builder);
            builder.Retain(_admission);
            var live = source.Entries.Select(entry => entry.Node).ToHashSet();
            foreach (DrawingNodeId2D id in _packets.Keys.Where(id => !live.Contains(id)).ToArray())
            {
                Packet removed = _packets[id];
                ClearRunPlans();
                removed.Dispose();
                _packets.Remove(id);
            }
        }

        if (target.LoadOp == AttachmentLoadOp.Clear)
        {
            GraphicsPipelineTexture texture = target.Image.Linked ?? builder.GetOrImportTexture(target.Image.Texture, target.Image.InitialState, target.Image.InitialScope);
            LRgba<double> color = target.ClearColor.ToLinear<double>().PremultiplyLinear<double>();
            builder.AddPass("drawing2d.packet-clear", context =>
            {
                using GraphicsPipelineRenderEncoder encoder = context.BeginRenderPass(new() { ColorAttachments = [new() { Texture = texture, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(color.R, color.G, color.B, color.A) }] });
                encoder.End();
            }).UseTexture(texture, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), discard: true);
            target = target with { LoadOp = AttachmentLoadOp.Load };
        }

        var run = new List<Placement>();
        foreach (DrawingSceneEntry2D entry in source.Entries.Where(entry => entry.Visible && (select is null || select(entry))))
        {
            token.ThrowIfCancellationRequested();
            Packet? packet = GetPacket(entry, target, resources, caps, token);
            if (packet is not null)
            {
                Matrix3x2 pixels = Matrix3x2.CreateScale(target.PixelScale) * Matrix3x2.CreateTranslation(-target.PixelOrigin);
                Matrix3x2 forward = packet.Inverse * entry.Transform * pixels;
                if (!Matrix3x2.Invert((entry.ViewportTransform ?? Matrix3x2.Identity) * pixels, out Matrix3x2 clip))
                {
                    throw new ArgumentException("Viewport transform must be invertible.");
                }

                run.Add(new(packet, forward, clip, entry.ViewportBounds!.Value));
                continue;
            }

            Flush();

            // The selected geometry component receives the same screen-space commands as before.
            DrawList2D transformed = Renderer2D.TransformPages([entry.Content], entry.Transform, entry.Clips);
            var fallbackEntry = new DrawingSceneEntry2D(entry.Node, transformed, Matrix3x2.Identity, [], ++_fallbackRevision, entry.PropertyRevision);
            DrawingSceneEntry2D[] entries = source.Entries.Select(candidate => candidate.Node == entry.Node ? fallbackEntry : candidate).ToArray();
            _fallback.Append(builder, new(source.Scene, entries), target, resources, caps, token, candidate => candidate.Node == entry.Node);
        }

        Flush();

        void Flush()
        {
            if (run.Count != 0)
            {
                RunPlan plan = GetRunPlan(run);
                AppendRun(builder, plan, run.ToArray(), target, token);
                run.Clear();
            }
        }
    }

    private void Initialize(IGraphicDevice device, DrawingPipelineResources2D resources)
    {
        if (_records is not null && ReferenceEquals(_pipelineResources, resources))
        {
            return;
        }

        if (_records is not null)
        {
            Clear();
        }

        _device = device;
        _pipelineResources = resources;
        _resourceLease = resources.Retain(device);
        ShaderArtifact artifact = resources.Pipeline(10).Desc.FragmentShader!.Artifact;
        _arenas.Add(_records = new(device, _storage, artifact));
        _arenas.Add(_paints = new(device, _storage, artifact));
        _arenas.Add(_numeric = new(device, _storage));
        _arenas.Add(_images = new(device, _storage, artifact));
        _arenas.Add(_metadata = new(device, _storage, artifact));
    }

    private Packet? GetPacket(DrawingSceneEntry2D entry, DrawingTarget2D target, DrawingPipelineResources2D resources, DeviceCaps caps, CancellationToken token)
    {
        try
        {
            return PreparePacket(entry, target, resources, caps, token);
        }
        catch (InvalidOperationException failure) when (_allowBatch && !_batchSuspended && GraphicsResidentBudget.IsExceeded(failure))
        {
            SuspendBatching();
            return PreparePacket(entry, target, resources, caps, token);
        }
    }

    private Packet? PreparePacket(DrawingSceneEntry2D entry, DrawingTarget2D target, DrawingPipelineResources2D resources, DeviceCaps caps, CancellationToken token)
    {
        if (entry.ViewportBounds is null || entry.LocalGeometryBounds is not { Width: > 0, Height: > 0 } bounds
            || entry.GeometryClip is not null || entry.FixedGeometryClips is { Count: > 0 })
        {
            return null;
        }

        Matrix3x2 local = entry.LocalGeometryTransform ?? Matrix3x2.Identity;
        var key = new Key(entry.Content, entry.ContentRevision, bounds, local, target.Description.Width, target.Description.Height);
        if (_packets.TryGetValue(entry.Node, out Packet? existing) && existing.Key == key)
        {
            return existing;
        }

        if (existing is not null)
        {
            ClearRunPlans();
            existing.Dispose();
            _packets.Remove(entry.Node);
        }

        if (!entry.Content.Commands.All(command => command is FillRectCommand2D { Paint.Root: DistanceFieldPaintNode2D }))
        {
            return null;
        }

        Vector2[] corners = [new(bounds.X, bounds.Y), new(bounds.X + bounds.Width, bounds.Y), new(bounds.X, bounds.Y + bounds.Height), new(bounds.X + bounds.Width, bounds.Y + bounds.Height)];
        Vector2 minimum = new(float.PositiveInfinity), maximum = new(float.NegativeInfinity);
        foreach (Vector2 point in corners)
        {
            var value = Vector2.Transform(point, local);
            minimum = Vector2.Min(minimum, value);
            maximum = Vector2.Max(maximum, value);
        }

        Vector2 extent = maximum - minimum;
        float scale = MathF.Min(target.Description.Width / extent.X, target.Description.Height / extent.Y);
        Matrix3x2 canonical = local * Matrix3x2.CreateTranslation(-minimum) * Matrix3x2.CreateScale(scale);
        if (!Matrix3x2.Invert(canonical, out Matrix3x2 inverse))
        {
            return null;
        }

        DrawList2D content = Renderer2D.TransformPages([entry.Content], canonical, []);
        var views = new List<IGraphicsTextureView>();
        DrawingRecordCompilation2D definition = DrawingRecordCompiler2D.Compile(content, target with { PixelScale = 1, PixelOrigin = Vector2.Zero }, caps, token, (_, view) => views.Add(view));
        if (definition.Pages.Any(page => !page.IsGlyph || page.Clips.Length != 1))
        {
            return null;
        }

        IDisposable budget = _storage.ReserveRecording(512);
        IDisposable retained;
        try
        {
            retained = ImageResourceRegistry2D.Retain([entry.Content]);
        }
        catch
        {
            budget.Dispose();
            throw;
        }

        var packet = new Packet(key, inverse, retained, budget);
        try
        {
            foreach (DrawingPageAnalysis2D page in definition.Pages)
            {
                packet.Pages.Add(new(this, page, definition, views, resources.Pipeline(10), token));
            }

            _packets.Add(entry.Node, packet);
            CompilationCount++;
            if (GraphicsAllocationProfiling.Log.IsEnabled())
            {
                GraphicsAllocationProfiling.Log.PacketPrepared(definition.Pages.Length, definition.Pages.Sum(page => page.Records.Length));
            }

            return packet;
        }
        catch
        {
            packet.Dispose();
            throw;
        }
    }

    private RunPlan GetRunPlan(IReadOnlyList<Placement> placements)
    {
        Packet first = placements[0].Packet;
        if (_runPlans.TryGetValue(first, out RunPlan? existing))
        {
            if (existing.Matches(placements))
            {
                RunPlanReuseCount++;
                existing.Reused = true;
                return existing;
            }

            _runPlanBytes -= existing.Bytes;
            _runPlans.Remove(first);
        }

        Packet[] packets = placements.Select(placement => placement.Packet).ToArray();
        DrawingPacketRange2D[] streams = packets.SelectMany(packet => packet.Pages).SelectMany(page => page.Streams).Distinct().ToArray();
        IGraphicsTextureView[] views = packets.SelectMany(packet => packet.Pages).SelectMany(page => page.Views).Distinct().ToArray();
        long bytes = 160L + (packets.Length * 8L) + (streams.Length * 8L) + (views.Length * 8L);
        var plan = new RunPlan(packets, streams, views, bytes);
        RunPlanBuildCount++;

        // Each packet already reserves 512 bytes for ownership/recording metadata.
        // At most half of that reservation backs shared run references. Larger or
        // overlapping run sets remain frame-owned instead of creating a new budget.
        long capacity = _packets.Count * 256L;
        if (bytes <= capacity)
        {
            if (bytes > capacity - _runPlanBytes)
            {
                ClearRunPlans();
            }

            _runPlans.Add(first, plan);
            _runPlanBytes += bytes;
        }

        return plan;
    }

    private void ClearRunPlans()
    {
        _runPlans.Clear();
        _runPlans.TrimExcess();
        _runPlanBytes = 0;
    }

    private void AppendRun(GraphicsPipelineBuilder builder, RunPlan plan, Placement[] run, DrawingTarget2D target, CancellationToken token)
    {
        Admission admission = _admission!;
        BatchFrame? batch = AcquireBatch(plan, run, admission, token);
        DrawingPacketRange2D[] streams = batch?.Streams ?? plan.Streams;
        DrawingPacketRange2D[] uploads = streams.Where(range => !range.Resident && !admission.Uploads.ContainsKey(range)).ToArray();
        if (uploads.Length != 0)
        {
            GraphicsPipelinePass copy = builder.AddPass("drawing2d.packet-upload", context =>
            {
                foreach (DrawingPacketRange2D range in uploads)
                {
                    range.Copy(context.Commands);
                }
            });
            var declared = new HashSet<object>(ReferenceEqualityComparer.Instance);
            foreach (DrawingPacketRange2D range in uploads)
            {
                range.Declare(builder, copy, true, declared);
                admission.Uploads.Add(range, copy);
            }
        }

        GraphicsPipelineTexture texture = target.Image.Linked ?? builder.GetOrImportTexture(target.Image.Texture, target.Image.InitialState, target.Image.InitialScope);
        GraphicsPipelinePass draw = builder.AddPass("drawing2d.packet-references", context =>
        {
            IGraphicsTextureView view = context.CreateTextureView(texture);
            IRenderEncoder encoder = context.Commands.BeginRenderPass(new() { Label = "drawing2d.packet-references", ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Load, StoreOp = AttachmentStoreOp.Store }] });
            encoder.SetRenderState(new() { Rasterization = new() { Cull = CullMode.None }, ColorTargets = [new() { BlendEnable = true, Color = new() { Source = BlendFactor.One, Destination = BlendFactor.OneMinusSourceAlpha }, Alpha = new() { Source = BlendFactor.One, Destination = BlendFactor.OneMinusSourceAlpha } }] });
            encoder.SetViewport(new(0, 0, target.Description.Width, target.Description.Height, 0, 1));
            encoder.SetScissor(new(0, 0, target.Description.Width, target.Description.Height));
            encoder.SetBlendConstant(default);
            encoder.SetStencilReference(0);
            int recordCount = 0, drawCount = 0;
            if (batch is not null)
            {
                encoder.SetIndexBuffer(batch.Indices.Data.SliceElements(0, 6));
                foreach (BatchDraw call in batch.Draws)
                {
                    if (call.Batch is { } group)
                    {
                        group.Draw(encoder, target, call.First, call.Count);
                        recordCount += checked((int)call.Count);
                        drawCount++;
                    }
                    else
                    {
                        DrawPages(run[call.PlacementIndex]);
                    }
                }
            }
            else
            {
                foreach (Placement placement in run)
                {
                    DrawPages(placement);
                }
            }

            encoder.End();
            if (GraphicsAllocationProfiling.Log.IsEnabled())
            {
                GraphicsAllocationProfiling.Log.PacketRecorded(recordCount, drawCount);
            }

            void DrawPages(Placement placement)
            {
                Packet packet = placement.Packet;
                Matrix3x2 forward = placement.Forward, clip = placement.Clip;
                Rect2D bounds = placement.Bounds;
                foreach (Page page in packet.Pages)
                {
                    encoder.SetPipeline(page.Pipeline);
                    var arguments = new DrawRangeArguments2D<DrawImageMetadata2D>(page.Records!, page.Metadata!, 0, page.Count, new(target.Description.Width, target.Description.Height), target.PixelOrigin, 0, 2)
                    {
                        PlacementLinear = new(forward.M11, forward.M12, forward.M21, forward.M22),
                        PlacementOffset = new(forward.M31, forward.M32, clip.M31, clip.M32),
                        ViewportLinear = new(clip.M11, clip.M12, clip.M21, clip.M22),
                        ViewportBounds = new(bounds.X, bounds.Y, bounds.X + bounds.Width, bounds.Y + bounds.Height),
                    };
                    recordCount += checked((int)page.Count);
                    if (!_scalarDraw && context.DeviceTarget is ShaderTarget.SpirV or ShaderTarget.Dxil)
                    {
                        page.Bindings.Draw(encoder, in arguments, 6, page.Count);
                        drawCount++;
                    }
                    else
                    {
                        for (uint index = 0; index < page.Count; index++)
                        {
                            DrawRangeArguments2D<DrawImageMetadata2D> selected = arguments with { FirstRecord = index, RecordCount = 1 };
                            page.Bindings.Draw(encoder, in selected, 6);
                            drawCount++;
                        }
                    }
                }
            }
        }).UseTexture(texture, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite));
        var reads = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (DrawingPacketRange2D range in streams)
        {
            range.Declare(builder, draw, false, reads);
        }

        foreach (IGraphicsTextureView view in plan.Views)
        {
            GraphicsPipelineTexture image = builder.GetOrImportTexture(view.Texture, TextureState.Sampled, DrawingPacketRange2D.Read);
            draw.UseTextureAccess(image, TextureState.Sampled, DrawingPacketRange2D.Read, false);
        }
    }

    private void Clear()
    {
        RetireBatch();
        _batchSuspended = false;
        ClearRunPlans();
        foreach (Packet packet in _packets.Values)
        {
            packet.Dispose();
        }

        _packets.Clear();
        foreach (IDisposable arena in _arenas)
        {
            arena.Dispose();
        }

        _arenas.Clear();
        foreach (IGraphicsSampler sampler in _samplers.Values)
        {
            sampler.Dispose();
        }

        _samplers.Clear();
        _resourceLease?.Dispose();
        _resourceLease = null;
        _pipelineResources = null;
        _records = null;
        _paints = null;
        _numeric = null;
        _images = null;
        _metadata = null;
        _admission = null;
    }

    private readonly record struct Placement(Packet Packet, Matrix3x2 Forward, Matrix3x2 Clip, Rect2D Bounds);

    private readonly record struct Key(DrawList2D Content, ulong Revision, Rect2D Bounds, Matrix3x2 Local, uint Width, uint Height);

    private sealed record RunPlan(Packet[] Packets, DrawingPacketRange2D[] Streams, IGraphicsTextureView[] Views, long Bytes)
    {
        internal bool Reused { get; set; }

        internal bool BatchUnsupported { get; set; }

        internal bool Matches(IReadOnlyList<Placement> placements)
        {
            if (Packets.Length != placements.Count)
            {
                return false;
            }

            for (int index = 0; index < Packets.Length; index++)
            {
                if (!ReferenceEquals(Packets[index], placements[index].Packet))
                {
                    return false;
                }
            }

            return true;
        }
    }

    private sealed class Packet(Key key, Matrix3x2 inverse, IDisposable resources, IDisposable budget) : IDisposable
    {
        internal Key Key { get; } = key;

        internal Matrix3x2 Inverse { get; } = inverse;

        internal List<Page> Pages { get; } = [];

        public void Dispose()
        {
            foreach (Page page in Pages)
            {
                page.Dispose();
            }

            resources.Dispose();
            budget.Dispose();
        }
    }

    private sealed class Page : IDisposable
    {
        private readonly ArgumentTablePlan _plan;
        private IDisposable? _analysisBudget;

        internal Page(DrawingPacketCommandBuffer2D owner, DrawingPageAnalysis2D page, DrawingRecordCompilation2D definition, List<IGraphicsTextureView> views, IGraphicsPipeline pipeline, CancellationToken token)
        {
            Pipeline = pipeline;
            Count = (uint)page.Records.Length;
            Views = page.References.Select(reference => views[reference.Texture]).Distinct().ToArray();
            _plan = new(owner._device!) { ReserveBudget = owner._storage.Reserve, ReturnBudget = owner._storage.Return };
            Bindings = _plan.CreateShaderResources();
            try
            {
                _analysisBudget = owner.ReserveBatchSource(page);
                if (_analysisBudget is not null)
                {
                    Analysis = page;
                    BatchBindings = new();
                }

                DrawingPacketArena2D<DrawRecord2D>.Range records = owner._records!.Rent(Count, () => page.Records);
                Streams.Add(records);
                Bindings.RegisterBuffer(records.Data, reference => Records = reference);
                DrawingPacketArena2D<DrawDirectoryEntry2D>.Range paints = owner._paints!.Rent((ulong)page.Paints.Length, () => page.Paints);
                Streams.Add(paints);
                IGpuRef<DrawDirectoryEntry2D>? paintRef = null;
                Bindings.RegisterBuffer(paints.Data, reference => paintRef = reference);
                DrawingPacketNumericArena2D.Range numeric = owner._numeric!.Rent((ulong)Math.Max(1, page.Numeric.Length), () => page.Numeric.Length == 0 ? [Vector4.Zero] : page.Numeric);
                Streams.Add(numeric);
                IGpuRef<Vector4>? numericRef = null;
                Bindings.RegisterBuffer(numeric.Data, reference => numericRef = reference);
                var imageValues = (ImagePaintData2D[])page.Images.Clone();
                foreach (DrawingPageReference2D reference in page.References)
                {
                    int descriptor = reference.Descriptor;
                    Bindings.RegisterTexture(views[reference.Texture], resolved => imageValues[descriptor] = imageValues[descriptor] with { Texture = resolved });
                    SamplerDesc description = reference.Sampler < 0 ? DrawingProgramLayout.Nearest : definition.Samplers[reference.Sampler];
                    if (!owner._samplers.TryGetValue(description, out IGraphicsSampler? sampler))
                    {
                        sampler = owner._device!.CreateSampler(description);
                        owner._samplers.Add(description, sampler);
                    }

                    BatchBindings?.TryAdd(new(reference.Texture, reference.Sampler), (views[reference.Texture], sampler));
                    Bindings.RegisterSampler(sampler, resolved => imageValues[descriptor] = imageValues[descriptor] with { Sampler = resolved });
                }

                DrawingPacketArena2D<ImagePaintData2D>.Range images = owner._images!.Rent((ulong)imageValues.Length, () => imageValues);
                Streams.Add(images);
                IGpuRef<ImagePaintData2D>? imageRef = null;
                Bindings.RegisterBuffer(images.Data, reference => imageRef = reference);
                DrawingPacketArena2D<DrawImageMetadata2D>.Range metadata = owner._metadata!.Rent(1, () => [new(paintRef!, paintRef!, numericRef!, imageRef!)]);
                Streams.Add(metadata);
                Bindings.RegisterBuffer(metadata.Data, reference => Metadata = reference);
                _plan.MaterializeResources([Bindings], token);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal DrawingPageAnalysis2D? Analysis { get; private set; }

        internal Dictionary<DistanceFieldBindingSource2D, (IGraphicsTextureView View, IGraphicsSampler Sampler)>? BatchBindings { get; private set; }

        internal IGraphicsPipeline Pipeline { get; }

        internal uint Count { get; }

        internal IGraphicsTextureView[] Views { get; }

        internal ShaderResources Bindings { get; }

        internal IGpuRef<DrawRecord2D>? Records { get; private set; }

        internal IGpuRef<DrawImageMetadata2D>? Metadata { get; private set; }

        internal List<DrawingPacketRange2D> Streams { get; } = [];

        public void Dispose()
        {
            _plan.Dispose();
            ReleaseBatchSource();
            foreach (DrawingPacketRange2D range in Streams)
            {
                range.Dispose();
            }
        }

        internal void ReleaseBatchSource()
        {
            Analysis = null;
            BatchBindings = null;
            _analysisBudget?.Dispose();
            _analysisBudget = null;
        }
    }

    private sealed class Admission(GraphicsPipelineBuilder builder) : IGraphicsPipelineAsyncPreparation
    {
        public bool RequiresAsyncPreparation => true;

        internal WeakReference<GraphicsPipelineBuilder> Builder { get; } = new(builder);

        internal Dictionary<DrawingPacketRange2D, GraphicsPipelinePass> Uploads { get; } = [];

        internal List<BatchRun> Batches { get; } = [];

        public void Validate()
        {
        }

        public void Prepare(GraphicsPipelinePreparationContext context) => throw new InvalidOperationException("Packet uploads require asynchronous preparation.");

        public async ValueTask PrepareAsync(GraphicsPipelinePreparationContext context, CancellationToken cancellationToken)
        {
            foreach ((DrawingPacketRange2D range, GraphicsPipelinePass pass) in Uploads)
            {
                range.Recorded = false;
                if (context.LivePasses.Contains(pass))
                {
                    await range.UploadAsync(cancellationToken).ConfigureAwait(false);
                }
            }
        }

        public void Dispose() => ReleaseBatches();

        internal void ReleaseBatches()
        {
            foreach (BatchRun batch in Batches)
            {
                batch.Release();
            }

            Batches.Clear();
        }
    }
}
