using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

// Cache immutable solid geometry or externally owned immutable distance-field images.
// Mutable external images remain live on every frame.
internal sealed class DrawingRasterCacheSceneState2D : IDrawingSceneComponentState2D
{
    private const long MaxCacheBytes = 128 * 1024 * 1024;
    private readonly GraphicsRendererStorage _owner;
    private readonly IDrawingSceneComponentState2D _geometry;
    private readonly Func<DrawingCommand2D, bool> _cacheable;
    private readonly List<IDisposable> _compositionResources = [];
    private readonly List<Layer> _layers = [];
    private IGraphicsPipeline? _pipeline;
    private WeakReference<GraphicsPipelineBuilder>? _builder;
    private IGraphicsCommandBuffer? _recorded;
    private long _bytes;
    private int _index;

    internal DrawingRasterCacheSceneState2D(GraphicsRendererStorage owner, IDrawingSceneComponentState2D? geometry = null, Func<DrawingCommand2D, bool>? cacheable = null)
    {
        _owner = owner;
        _geometry = geometry ?? new DrawingScanlineSceneState(owner);
        _cacheable = cacheable ?? SolidGeometry;
    }

    public void Dispose()
    {
        foreach (IDisposable resource in _compositionResources.AsEnumerable().Reverse())
        {
            resource.Dispose();
        }

        _geometry.Dispose();
        foreach (Layer layer in _layers)
        {
            layer.Dispose();
        }
    }

    public void Recorded(IGraphicsCommandBuffer commands)
    {
        _recorded = commands;
        _geometry.Recorded(commands);
    }

    public bool Complete(IGraphicsCommandBuffer commands)
    {
        if (!ReferenceEquals(commands, _recorded))
        {
            return false;
        }

        _geometry.Complete(commands);
        foreach (Layer layer in _layers.Where(layer => layer.Pending && layer.Recorded))
        {
            layer.Ready = true;
            layer.Initialized = true;
            layer.Pending = false;
            layer.Recorded = false;
        }

        _recorded = null;
        return true;
    }

    public void Append(GraphicsPipelineBuilder builder, DrawingComponentScene2D source, DrawingTarget2D target, DrawingPipelineResources2D resources, DeviceCaps caps, CancellationToken token, Predicate<DrawingSceneEntry2D>? select = null)
    {
        if (_builder is null || !_builder.TryGetTarget(out GraphicsPipelineBuilder? previous) || !ReferenceEquals(previous, builder))
        {
            _builder = new(builder);
            _index = 0;
            foreach (Layer item in _layers)
            {
                // A failed/discarded admission must never publish its partial raster.
                if (item.Pending)
                {
                    Release(item);
                }
            }
        }

        int index = _index++;
        if (index == _layers.Count)
        {
            _layers.Add(new());
        }

        Layer layer = _layers[index];
        DrawingSceneEntry2D[] members = source.Entries.Where(entry => entry.Visible && (select is null || select(entry))).ToArray();
        bool eligible = caps.ShaderTarget == ShaderTarget.Dxil && target.Description.MipLevels == 1 && target.Description.ArrayLayers == 1 && target.Description.Format is TextureFormat.Rgba8Srgb or TextureFormat.Rgba8Unorm && members.Length > 0 && members.All(entry => entry.Content.Commands.All(_cacheable));
        bool same = eligible && ReferenceEquals(layer.Source, source.Scene) && layer.Target == Key(target) && SameMembers(layer.Members, members);
        if (!same)
        {
            if (layer.Target != Key(target))
            {
                Release(layer);
            }

            layer.Ready = false;
            layer.Members = members;
            layer.Source = source.Scene;
            layer.Target = Key(target);
            _geometry.Append(builder, source, target, resources, caps, token, select);
            return;
        }

        if (!layer.Ready)
        {
            if (layer.Texture is null && !Allocate(layer, builder.Device!, target))
            {
                _geometry.Append(builder, source, target, resources, caps, token, select);
                return;
            }

            layer.Pending = true;
            GraphicsPipelineTexture texture = builder.GetOrImportTexture(layer.Texture!, layer.Initialized ? TextureState.Sampled : TextureState.Undefined, layer.Initialized ? new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead) : default);
            _geometry.Append(builder, source, target with { Description = target.Description with { Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled }, Image = new(texture), LoadOp = AttachmentLoadOp.Clear, ClearColor = default }, resources, caps, token, select);
            builder.AddPass("drawing2d.raster-cache-ready", _ => layer.Recorded = true)
                .UseTexture(texture, TextureState.Sampled, new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead)).KeepAlive();
        }

        AppendComposite(builder, layer, target);
    }

    internal static bool SolidGeometry(DrawingCommand2D command) => command switch
    {
        FillPathCommand2D { Paint.Root: SolidPaintNode2D } => true,
        StrokePathCommand2D { Paint.Root: SolidPaintNode2D } => true,
        FillRectCommand2D { Paint.Root: SolidPaintNode2D } => true,
        FillRoundedRectCommand2D { Paint.Root: SolidPaintNode2D } => true,
        FillCircleCommand2D { Paint.Root: SolidPaintNode2D } => true,
        DrawLineCommand2D { Paint.Root: SolidPaintNode2D } => true,
        _ => false,
    };

    private static ClearColor LinearClear(DrawingTarget2D target)
    {
        LRgba<float> color = target.ClearColor.ToLinear<float>().PremultiplyLinear<float>();
        return new(color.R, color.G, color.B, color.A);
    }

    private static DrawingTargetInfo2D Key(DrawingTarget2D target) => new()
    {
        Description = target.Description,
        PixelScale = target.PixelScale,
        PixelOrigin = target.PixelOrigin,
        TessellationPrecision = target.TessellationPrecision,
        RetainVectorClips = target.RetainVectorClips,
    };

    private static bool SameMembers(DrawingSceneEntry2D[] first, DrawingSceneEntry2D[] second)
    {
        if (first.Length != second.Length)
        {
            return false;
        }

        for (int index = 0; index < first.Length; index++)
        {
            DrawingSceneEntry2D a = first[index], b = second[index];
            if (a with { Clips = b.Clips, FixedGeometryClips = b.FixedGeometryClips } != b || !a.Clips.SequenceEqual(b.Clips)
                || !(a.FixedGeometryClips ?? []).SequenceEqual(b.FixedGeometryClips ?? []))
            {
                return false;
            }
        }

        return true;
    }

    private void AppendComposite(GraphicsPipelineBuilder builder, Layer layer, DrawingTarget2D target)
    {
        GraphicsPipelineTexture source = builder.GetOrImportTexture(layer.Texture!, layer.Initialized ? TextureState.Sampled : TextureState.Undefined, layer.Initialized ? new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead) : default);
        GraphicsPipelineTexture destination = target.Image.Linked ?? builder.GetOrImportTexture(target.Image.Texture, target.Image.InitialState, target.Image.InitialScope);
        SamplerDesc sampler = new() { MinFilter = FilterMode.Nearest, MagFilter = FilterMode.Nearest, MipmapFilter = FilterMode.Nearest, AddressU = AddressMode.ClampToEdge, AddressV = AddressMode.ClampToEdge, LodMaxClamp = 0 };
        GraphicsPipelinePass pass = builder.AddPass("drawing2d.raster-cache-composite", context =>
        {
            using GraphicsPipelineRenderEncoder render = context.BeginRenderPass(new() { ColorAttachments = [new() { Texture = destination, LoadOp = target.LoadOp, StoreOp = AttachmentStoreOp.Store, ClearValue = LinearClear(target) }] });
            render.SetPipeline(_pipeline!);
            render.SetRenderState(new()
            {
                Rasterization = new() { Cull = CullMode.None },
                ColorTargets = [new() { BlendEnable = true, Color = new() { Source = BlendFactor.One, Destination = BlendFactor.OneMinusSourceAlpha }, Alpha = new() { Source = BlendFactor.One, Destination = BlendFactor.OneMinusSourceAlpha } }],
            });
            render.SetViewport(new(0, 0, target.Description.Width, target.Description.Height, 0, 1));
            render.SetScissor(new(0, 0, target.Description.Width, target.Description.Height));
            render.SetBlendConstant(default);
            render.SetStencilReference(0);
            var arguments = new RasterCacheArguments2D(context.GetGpuRef(source), context.GetGpuRef(sampler), new(target.Description.Width, target.Description.Height));
            render.SetArguments(in arguments);
            render.Draw(3);
        }).UseTexture(source, new TextureViewDesc(), TextureState.Sampled, new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead))
            .UseSampler(sampler).UseTexture(destination, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, target.LoadOp == AttachmentLoadOp.Clear ? ResourceAccess.ColorWrite : ResourceAccess.ColorRead | ResourceAccess.ColorWrite), discard: target.LoadOp == AttachmentLoadOp.Clear);
        pass.AttachPreparedPayload(builder.CreatePreparedPayload());
    }

    private bool Allocate(Layer layer, IGraphicDevice device, DrawingTarget2D target)
    {
        long bytes = checked((long)target.Description.Width * target.Description.Height * 4);
        if (bytes > MaxCacheBytes - _bytes)
        {
            return false;
        }

        IDisposable budget;
        try
        {
            budget = _owner.ReserveRecording(bytes + 1024);
        }
        catch (InvalidOperationException failure) when (GraphicsResidentBudget.IsExceeded(failure))
        {
            return false;
        }

        try
        {
            if (_pipeline is null)
            {
                _compositionResources.Add(_owner.ReserveRecording(4096));
                IGraphicsShader vertex = device.CreateShader(ShaderArtifact.LoadEmbedded(typeof(Renderer2D).Assembly, "Lumyte.Drawing2D.raster-cache-vertex.lshader"));
                _compositionResources.Add(vertex);
                IGraphicsShader fragment = device.CreateShader(ShaderArtifact.LoadEmbedded(typeof(Renderer2D).Assembly, "Lumyte.Drawing2D.raster-cache-fragment.lshader"));
                _compositionResources.Add(fragment);
                _pipeline = device.CreateGraphicsPipeline(new() { VertexShader = vertex, FragmentShader = fragment });
                _compositionResources.Add(_pipeline);
            }

            layer.Texture = device.CreateTexture(target.Description with { Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled });
            layer.Budget = budget;
            layer.Bytes = bytes;
            _bytes += bytes;
            return true;
        }
        catch
        {
            layer.Dispose();
            budget.Dispose();
            throw;
        }
    }

    private void Release(Layer layer)
    {
        _bytes -= layer.Bytes;
        layer.Dispose();
    }

    private sealed class Layer : IDisposable
    {
        internal DrawingScene2D? Source { get; set; }

        internal DrawingTargetInfo2D? Target { get; set; }

        internal DrawingSceneEntry2D[] Members { get; set; } = [];

        internal IGraphicsTexture? Texture { get; set; }

        internal IDisposable? Budget { get; set; }

        internal long Bytes { get; set; }

        internal bool Ready { get; set; }

        internal bool Initialized { get; set; }

        internal bool Pending { get; set; }

        internal bool Recorded { get; set; }

        public void Dispose()
        {
            Texture?.Dispose();
            Budget?.Dispose();
            Texture = null;
            Budget = null;
            Bytes = 0;
            Ready = Initialized = Pending = Recorded = false;
        }
    }
}
