namespace Lumyte.Pipelines.Execution;

internal sealed class CpuBinaryNode<TLeft, TRight, TResult>(CpuSlot<TLeft> left, CpuSlot<TRight> right, CpuSlot<TResult> output, Func<TLeft, TRight, TResult> operation) : CpuWorkNode<TResult>(output, false)
{
    private protected override TResult Invoke() => operation(left.Get(), right.Get());
}
