using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks component composition through the public builder for immediate and retained inputs.</summary>
public sealed partial class DrawingComponentBuilderTests
{
    private static TextureDesc Description() => new() { Width = 64, Height = 48, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment };

    private static DrawList2D Recording(bool pathsOnly = false)
    {
        var path = new PathBuilder2D();
        path.MoveTo(new(2, 2));
        path.LineTo(new(20, 2));
        path.LineTo(new(20, 20));
        path.LineTo(new(2, 20));
        path.Close();
        Path2D geometry = path.Build();
        var canvas = new Canvas2D();
        canvas.Begin();
        if (pathsOnly)
        {
            canvas.FillPath(geometry, new SRgba<float>(1, 0, 0, 0.5f));
            return canvas.End();
        }

        canvas.FillRect(new(0, 0, 24, 24), new SRgba<float>(0, 0, 1, 1));
        canvas.FillPath(geometry, new SRgba<float>(1, 0, 0, 0.5f));
        canvas.FillRect(new(1, 1, 12, 12), new SRgba<float>(0, 1, 0, 0.5f));
        canvas.FillPath(geometry, new SRgba<float>(1, 1, 0, 0.5f));
        canvas.FillRect(new(2, 2, 4, 4), new SRgba<float>(1, 1, 1, 1));
        return canvas.End();
    }

    private sealed class Definition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
            => renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
    }
}
