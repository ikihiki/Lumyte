namespace Lumyte.Pipelines.Execution;

internal sealed class CpuNodeFactory(Func<CpuInstanceMap, int[], CpuNode> create, bool isAsynchronous = false)
{
    internal bool IsAsynchronous { get; } = isAsynchronous;

    internal CpuNode Create(CpuInstanceMap slots, int[] map) => create(slots, map);
}
