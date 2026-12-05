using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed class DrawingStageShape<T>(DrawingProgramLayout program, Func<T, DrawingStageRun> run)
{
    private GraphicsShape<T>? _shape;

    internal DrawingProgramLayout Program { get; } = program;

    internal GraphicsResourceField[] Fields { get; } = program.Resources.Select(resource => resource.Field(run)).ToArray();

    internal GraphicsShape<T> Shape => _shape ??= new(Fields);
}
