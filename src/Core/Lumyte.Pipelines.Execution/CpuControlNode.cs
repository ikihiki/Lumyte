namespace Lumyte.Pipelines.Execution;

internal sealed class CpuControlNode : CpuNode
{
    private protected override void Start() => Completion.TryComplete();
}
