namespace Lumyte.Pipelines.Execution;

internal sealed class CpuAsyncUnaryNode<T, TResult>(CpuSlot<T> source, CpuSlot<TResult> output, Func<T, CancellationToken, ValueTask<TResult>> operation) : CpuWorkNode<TResult>(output, true)
{
    private protected override ValueTask<TResult> InvokeAsync(CancellationToken token) => operation(source.Get(), token);
}
