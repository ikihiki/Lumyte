namespace Lumyte.Pipelines.Execution;

internal sealed class CpuAsyncBinaryNode<TLeft, TRight, TResult>(CpuSlot<TLeft> left, CpuSlot<TRight> right, CpuSlot<TResult> output, Func<TLeft, TRight, CancellationToken, ValueTask<TResult>> operation) : CpuWorkNode<TResult>(output, true)
{
    private protected override ValueTask<TResult> InvokeAsync(CancellationToken token) => operation(left.Get(), right.Get(), token);
}
