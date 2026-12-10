namespace Lumyte.Pipelines.Execution;

internal sealed class CpuNode4<T1, T2, T3, T4, TResult>(CpuSlot<T1> input1, CpuSlot<T2> input2, CpuSlot<T3> input3, CpuSlot<T4> input4, CpuSlot<TResult> output, Func<T1, T2, T3, T4, TResult> operation) : CpuWorkNode<TResult>(output, false)
{
    private protected override TResult Invoke() => operation(input1.Get(), input2.Get(), input3.Get(), input4.Get());
}
