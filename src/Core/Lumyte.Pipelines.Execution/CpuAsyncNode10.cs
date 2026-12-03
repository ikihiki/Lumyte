namespace Lumyte.Pipelines.Execution;

internal sealed class CpuAsyncNode10<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, TResult>(CpuSlot<T1> input1, CpuSlot<T2> input2, CpuSlot<T3> input3, CpuSlot<T4> input4, CpuSlot<T5> input5, CpuSlot<T6> input6, CpuSlot<T7> input7, CpuSlot<T8> input8, CpuSlot<T9> input9, CpuSlot<T10> input10, CpuSlot<TResult> output, Func<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, CancellationToken, ValueTask<TResult>> operation) : CpuWorkNode<TResult>(output, true)
{
    private protected override ValueTask<TResult> InvokeAsync(CancellationToken token) => operation(input1.Get(), input2.Get(), input3.Get(), input4.Get(), input5.Get(), input6.Get(), input7.Get(), input8.Get(), input9.Get(), input10.Get(), token);
}
