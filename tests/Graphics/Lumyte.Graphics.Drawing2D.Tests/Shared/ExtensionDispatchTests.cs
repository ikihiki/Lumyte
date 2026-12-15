using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using RenderGraphBuilder = Lumyte.Graphics.Pipelines.GraphicsPipelineBuilder;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks external typed renderer dispatch and graph ownership without a GPU backend.</summary>
public sealed partial class ExtensionDispatchTests
{
    private static Path2D Triangle()
    {
        var builder = new PathBuilder2D();
        builder.MoveTo(Vector2.Zero);
        builder.LineTo(new Vector2(8, 0));
        builder.LineTo(new Vector2(0, 8));
        builder.Close();
        return builder.Build();
    }

    private static RenderGraphDrawList2D RectList()
    {
        var canvas = new RenderGraphCanvas2D();
        canvas.Begin();
        canvas.FillRect(new Rect2D(0, 0, 8, 8), new SRgba<float>(1, 1, 1, 1));
        return canvas.End();
    }

    private static RenderGraphDrawList2D RectAndPathList()
    {
        var canvas = new RenderGraphCanvas2D();
        canvas.Begin();
        var color = new SRgba<float>(1, 1, 1, 1);
        canvas.FillRect(new Rect2D(0, 0, 8, 8), color);
        canvas.FillPath(Triangle(), color);
        return canvas.End();
    }

    private static (RenderTargetBinding2D Target, DrawingGraphBindings2D Bindings) BindTarget(RenderGraphBuilder graph, IGraphicsTexture texture)
    {
        GraphicsPipelineTexture handle = graph.ImportTexture(texture, TextureState.ColorAttachment, new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite));
        var bindings = new DrawingGraphBindings2D(graph);
        bindings.BindTexture(texture, handle);
        return (new RenderTargetBinding2D
        {
            Texture = handle,
            Description = new TextureDesc
            {
                Width = texture.Width,
                Height = texture.Height,
                Format = texture.Format,
                Usage = texture.Usage,
            },
        }, bindings);
    }
}
