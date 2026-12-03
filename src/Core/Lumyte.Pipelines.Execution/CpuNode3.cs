namespace Lumyte.Pipelines.Execution;

internal sealed class CpuNode3<T1, T2, T3, TResult>(CpuSlot<T1> input1, CpuSlot<T2> input2, CpuSlot<T3> input3, CpuSlot<TResult> output, Func<T1, T2, T3, TResult> operation) : CpuWorkNode<TResult>(output, false)
{
    private protected override TResult Invoke() => operation(input1.Get(), input2.Get(), input3.Get());
}
