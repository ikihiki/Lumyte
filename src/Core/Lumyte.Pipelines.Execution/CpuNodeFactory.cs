namespace Lumyte.Pipelines.Execution;

internal sealed class CpuNodeFactory(Func<CpuInstanceMap, int[], CpuNode> create)
{
    internal CpuNode Create(CpuInstanceMap slots, int[] map) => create(slots, map);
}
