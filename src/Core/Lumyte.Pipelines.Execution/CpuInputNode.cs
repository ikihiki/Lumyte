namespace Lumyte.Pipelines.Execution;

internal sealed class CpuInputNode<T>(CpuSlot<T> input) : CpuNode
{
    private protected override void Start()
    {
        input.Get();
        Completion.TryComplete();
    }
}
