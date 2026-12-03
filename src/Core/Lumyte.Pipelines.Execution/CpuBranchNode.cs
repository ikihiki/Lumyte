namespace Lumyte.Pipelines.Execution;

internal sealed class CpuBranchNode(CpuSlot<bool> decision) : CpuNode
{
    private protected override void Start() => Completion.TryComplete(decision.Get());
}
