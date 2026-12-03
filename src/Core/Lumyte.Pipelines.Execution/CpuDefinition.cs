namespace Lumyte.Pipelines.Execution;

internal sealed class CpuDefinition(CpuNodeFactory[] factories, PipelineTemplate metadata, int[][] gates, PipelineBudget budget)
{
    internal CpuNodeFactory[] Factories { get; } = factories;

    internal PipelineTemplate Metadata { get; } = metadata;

    internal int[][] Gates { get; } = gates;

    internal PipelineBudget Budget { get; } = budget;

    internal CpuNode[] Create(CpuInstanceMap slots)
    {
        int[] map = Enumerable.Range(0, Factories.Length).ToArray();
        var nodes = new CpuNode[Factories.Length];
        for (int i = 0; i < nodes.Length; i++)
        {
            nodes[i] = Factories[i].Create(slots, map);
            nodes[i].Activation = Gates[i].Select(stage => slots.At(stage)).ToArray();
        }

        return nodes;
    }
}
