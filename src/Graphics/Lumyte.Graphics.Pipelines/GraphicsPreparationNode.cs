namespace Lumyte.Graphics.Pipelines;

internal abstract class GraphicsPreparationNode(string name, int input, bool asynchronous, bool boundary)
{
    internal string Name { get; } = name;

    internal int Input { get; } = input;

    internal bool IsAsynchronous { get; } = asynchronous;

    internal bool IsBoundary { get; } = boundary;

    internal abstract ValueTask<object?> ExecuteAsync(GraphicsTemplatePreparationContext context, object? value, CancellationToken token);
}
