using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Resources;
using Lumyte.Resources.Graphics.Drawing2D;
using Lumyte.Resources.Graphics.Drawing2D.RenderGraph;
using Graph = Lumyte.Graphics.Pipelines.GraphicsPipelineBuilder;

namespace Lumyte.UI.SampleSupport;

internal sealed class UiGraphFrame : IDisposable
{
    private readonly IDisposable _prepared;
    private readonly IDisposable _renderer;
    private bool _preparedReturned;
    private bool _rendererReturned;

    internal UiGraphFrame(IDisposable prepared, IDisposable renderer)
    {
        _prepared = prepared;
        _renderer = renderer;
    }

    public void Dispose()
    {
        if (!_preparedReturned)
        {
            _prepared.Dispose();
            _preparedReturned = true;
        }

        if (!_rendererReturned)
        {
            _renderer.Dispose();
            _rendererReturned = true;
        }
    }

    internal static async ValueTask<UiGraphFrame> AppendAsync(Graph graph, RenderGraphDrawList2D list, RenderTargetBinding2D target, DrawingGraphBindings2D bindings, DrawingCommandRenderers2D renderers, ResourceReference<Renderer2DResource>? reference = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(graph);
        if (reference is null && renderers.IsBuiltin && !list.HasCallbackEffects)
        {
            IGraphicDevice device = graph.Device ?? throw new InvalidOperationException("Drawing templates require a device.");
            var sources = new List<IGraphicsTextureView>();
            var template = DrawingPipelineTemplate2D.Compile(list, new() { Description = target.Description, PixelScale = target.PixelScale, PixelOrigin = target.PixelOrigin, LoadOp = target.LoadOp, ClearColor = target.ClearColor }, device.Caps, cancellationToken, (slot, view) => sources.Add(view));
            var resources = new DrawingPipelineResources2D(device);
            try
            {
                var inputs = new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> { [template.Target] = target.Texture };
                for (int slot = 0; slot < sources.Count; slot++)
                {
                    inputs.Add(template.Textures[slot], bindings.GetTexture(sources[slot].Texture));
                }

                graph.Invoke(template.Template, inputs, new GraphicsTemplateArguments().Set(template.Resources, resources).Set(template.EffectShaders!, null));
                return new(template, resources);
            }
            catch
            {
                template.Dispose();
                resources.Dispose();
                throw;
            }
        }

        // Explicit resource-manager/custom-strategy or arbitrary-callback compatibility adapter.
        RenderGraphRenderer2D renderer = reference is null
            ? new(renderers, list, target, bindings)
            : reference.CreateRenderGraphRenderer(renderers, list, target, bindings);
        try
        {
            PreparedDrawingPasses2D prepared = await graph.Append2D(renderer, cancellationToken);
            return new(prepared, renderer);
        }
        catch (Exception failure)
        {
            try
            {
                renderer.Dispose();
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(failure, cleanup);
            }

            throw;
        }
    }
}
