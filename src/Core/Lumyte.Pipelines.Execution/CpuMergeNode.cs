namespace Lumyte.Pipelines.Execution;

internal sealed class CpuMergeNode<T>(CpuSlot<T> left, CpuSlot<T> right, CpuSlot<T> output) : CpuNode
{
    private protected override void Start()
    {
        if (left.HasValue == right.HasValue)
        {
            throw new InvalidOperationException("Merge requires exactly one available candidate.");
        }

        output.Set(left.HasValue ? left.Get() : right.Get());
        Completion.TryComplete();
    }
}
