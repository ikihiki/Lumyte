namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Contains the invocation-local result of the GeometryDraw component.</summary>
public sealed class GeometryDraw
{
    internal GeometryDraw(DrawingStageRun run)
    {
        Run = run;
    }

    internal DrawingStageRun Run { get; }
}
