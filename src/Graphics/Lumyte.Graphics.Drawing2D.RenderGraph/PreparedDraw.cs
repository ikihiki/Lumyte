namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Contains the invocation-local result of the PreparedDraw component.</summary>
public sealed class PreparedDraw
{
    internal PreparedDraw(DrawingStageRun run)
    {
        Run = run;
    }

    internal DrawingStageRun Run { get; }
}
