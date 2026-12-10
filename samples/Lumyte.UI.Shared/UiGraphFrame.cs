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

    internal static async ValueTask<UiGraphFrame> AppendAsync(GraphicsPipelineSession? session, Graph graph, RenderGraphDrawList2D list, RenderTargetBinding2D target, DrawingGraphBindings2D bindings, DrawingCommandRenderers2D renderers, ResourceReference<Renderer2DResource>? reference = null, CancellationToken cancellationToken = default, DrawingTextureInput2D? frameTarget = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        if (reference is null && renderers.IsBuiltin && !list.HasCallbackEffects && frameTarget is { } nativeTarget)
        {
            ArgumentNullException.ThrowIfNull(session);
            IGraphicDevice device = graph.Device ?? throw new InvalidOperationException("Drawing templates require a device.");
            DrawingRenderer2D standard = new StandardDrawingPipelineBuilder2D().Build(session);
            var resources = new DrawingPipelineResources2D(device);
            try
            {
                standard.AppendTo(
                    graph,
                    list,
                    new DrawingTarget2D
                    {
                        Image = nativeTarget,
                        Description = target.Description,
                        PixelScale = target.PixelScale,
                        PixelOrigin = target.PixelOrigin,
                        LoadOp = target.LoadOp,
                        ClearColor = target.ClearColor,
                    },
                    resources,
                    cancellationToken: cancellationToken);
                return new(standard, resources);
            }
            catch
            {
                standard.Dispose();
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
