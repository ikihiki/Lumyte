namespace Lumyte.Pipelines.Execution;

internal sealed class CpuRelayNode<T>(CpuSlot<T> source, CpuSlot<T> output) : CpuNode
{
    private protected override void Start()
    {
        output.Set(source.Get());
        Completion.TryComplete();
    }
}
