namespace Lumyte.Pipelines.Execution;

internal sealed class CpuNode7<T1, T2, T3, T4, T5, T6, T7, TResult>(CpuSlot<T1> input1, CpuSlot<T2> input2, CpuSlot<T3> input3, CpuSlot<T4> input4, CpuSlot<T5> input5, CpuSlot<T6> input6, CpuSlot<T7> input7, CpuSlot<TResult> output, Func<T1, T2, T3, T4, T5, T6, T7, TResult> operation) : CpuWorkNode<TResult>(output, false)
{
    private protected override TResult Invoke() => operation(input1.Get(), input2.Get(), input3.Get(), input4.Get(), input5.Get(), input6.Get(), input7.Get());
}
