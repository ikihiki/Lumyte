namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Identifies invocation-local draw buffers initialized by the explicit GPU transfer component.</summary>
public sealed class TransferredDraw
{
    internal TransferredDraw(DrawingStageRun run)
    {
        Run = run;
    }

    internal DrawingStageRun Run { get; }
}
