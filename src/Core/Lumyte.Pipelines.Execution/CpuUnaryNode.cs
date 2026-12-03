namespace Lumyte.Pipelines.Execution;

internal sealed class CpuUnaryNode<T, TResult>(CpuSlot<T> source, CpuSlot<TResult> output, Func<T, TResult> operation) : CpuWorkNode<TResult>(output, false)
{
    private protected override TResult Invoke() => operation(source.Get());
}
