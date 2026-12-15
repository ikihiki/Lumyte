using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using Graph = Lumyte.Graphics.Pipelines.GraphicsPipelineBuilder;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks fixture-scoped pipeline reuse without sharing graph-local storage.</summary>
public sealed partial class SharedDrawingResourceTests
{
    private static async Task PrepareAsync(ProfilingDevice device, DrawingResourceState2D state, SRgba<float> color)
    {
        using var graph = new Graph(device);
        using RenderGraphRenderer2D renderer = CreateRenderer(graph, state, color);
        using PreparedDrawingPasses2D prepared = await graph.Append2D(renderer);
        renderer.Dispose();
        using CompiledGraphicsPipeline compiled = graph.Compile();
        using var commands = new ProfilingCommands();
        compiled.Record(commands);
        commands.Dispose();
    }

    private static RenderGraphRenderer2D CreateRenderer(Graph graph, DrawingResourceState2D state, SRgba<float> color)
    {
        var description = new TextureDesc { Width = 4, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment };
        GraphicsPipelineTexture target = graph.CreateTexture(description);
        graph.MarkOutput(target);
        var canvas = new RenderGraphCanvas2D();
        canvas.Begin();
        canvas.FillCircle(new(2), 1, color);
        return new(DrawingCommandRenderers2D.CreateDefault(), canvas.End(), new() { Texture = target, Description = description, LoadOp = AttachmentLoadOp.Clear }, new(graph), state);
    }
}
