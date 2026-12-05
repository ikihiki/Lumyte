namespace Lumyte.Graphics.Pipelines;

internal sealed class GraphicsPreparationNode<T, TResult>(string name, int input, Func<GraphicsTemplatePreparationContext, T, CancellationToken, ValueTask<TResult>> operation, bool asynchronous, bool boundary = false) : GraphicsPreparationNode(name, input, asynchronous, boundary)
{
    internal override ValueTask<object?> ExecuteAsync(GraphicsTemplatePreparationContext context, object? value, CancellationToken token)
        => GraphicsPreparationOperation.Map(operation(context, (T)value!, token), result =>
        {
            if (result is IDisposable owner)
            {
                context.Own(owner);
            }

            return (object?)result;
        });
}
