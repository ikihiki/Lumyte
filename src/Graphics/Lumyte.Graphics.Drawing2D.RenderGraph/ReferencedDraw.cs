namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Contains the invocation-local result of the ReferencedDraw component.</summary>
public sealed class ReferencedDraw
{
    internal ReferencedDraw(DrawingStageRun run)
    {
        Run = run;
    }

    internal DrawingStageRun Run { get; }
}
