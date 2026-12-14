namespace Lumyte.Pipelines.Execution;

internal sealed class CpuAsyncNode4<T1, T2, T3, T4, TResult>(CpuSlot<T1> input1, CpuSlot<T2> input2, CpuSlot<T3> input3, CpuSlot<T4> input4, CpuSlot<TResult> output, Func<T1, T2, T3, T4, CancellationToken, ValueTask<TResult>> operation) : CpuWorkNode<TResult>(output, true)
{
    private protected override ValueTask<TResult> InvokeAsync(CancellationToken token) => operation(input1.Get(), input2.Get(), input3.Get(), input4.Get(), token);
}
