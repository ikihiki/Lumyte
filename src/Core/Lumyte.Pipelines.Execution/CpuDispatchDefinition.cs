namespace Lumyte.Pipelines.Execution;

internal sealed class CpuDispatchDefinition
{
    private readonly int[] _logical;
    private readonly Dictionary<int, CpuSubPipelineInfo> _collapsed;
    private readonly PipelineTemplate _logicalMetadata;
    private readonly PipelineBudget _budget;

    internal CpuDispatchDefinition(PipelineTemplate metadata, IReadOnlyList<CpuSubPipelineInfo> groups, PipelineBudget budget)
    {
        _logicalMetadata = metadata;
        _budget = budget;
        _collapsed = [];
        int[] representative = Enumerable.Range(0, metadata.Stages.Length).ToArray();
        foreach (CpuSubPipelineInfo group in groups)
        {
            if (group.ExecutionMode != CpuSubPipelineExecutionMode.SingleCommand)
            {
                continue;
            }

            bool contained = false;
            for (int? parent = group.ParentId; parent is int id; parent = groups[id].ParentId)
            {
                contained |= groups[id].ExecutionMode == CpuSubPipelineExecutionMode.SingleCommand;
            }

            if (contained)
            {
                continue;
            }

            _collapsed.Add(group.EntryStage, group);
            foreach (int member in group.Stages)
            {
                representative[member] = group.EntryStage;
            }
        }

        _logical = Enumerable.Range(0, representative.Length).Where(stage => representative[stage] == stage).ToArray();
        int[] physical = new int[representative.Length];
        for (int i = 0; i < _logical.Length; i++)
        {
            physical[_logical[i]] = i;
        }

        int[] map = representative.Select(stage => physical[stage]).ToArray();
        var exits = _collapsed.Values.Select(group => group.ExitStage).ToHashSet();
        PipelineDependency[] edges = metadata.Dependencies.ToArray().Where(edge => map[edge.Before] != map[edge.After])
            .Select(edge => new PipelineDependency(map[edge.Before], map[edge.After], edge.Condition == PipelineCondition.Success && exits.Contains(edge.Before) ? PipelineCondition.True : edge.Condition)).Distinct().ToArray();
        Metadata = new PipelineTemplate(_logical.Select(stage => metadata.Stages[stage]).ToArray(), edges, budget);
    }

    internal PipelineTemplate Metadata { get; }

    internal int[] BoundaryStages => Enumerable.Range(0, _logical.Length).Where(index => _collapsed.ContainsKey(_logical[index])).ToArray();

    internal bool IsQueuedLogical(int logical) => Array.BinarySearch(_logical, logical) >= 0 && !_collapsed.ContainsKey(logical);

    internal int? BoundaryParent(int physical) => _collapsed.TryGetValue(_logical[physical], out CpuSubPipelineInfo? group) ? group.ParentId : null;

    internal int LogicalStage(int physical) => _logical[physical];

    internal CpuBoundaryRunner?[] CreateBoundaries(CpuNode[] logical, CpuInstanceMap slots, IReadOnlyList<CpuSubPipelineInfo> groups)
    {
        var boundaries = new CpuBoundaryRunner?[_logical.Length];
        for (int i = 0; i < boundaries.Length; i++)
        {
            int stage = _logical[i];
            if (_collapsed.TryGetValue(stage, out CpuSubPipelineInfo? group))
            {
                int[] members = group.Stages.ToArray();
                var map = new Dictionary<int, int>(members.Length);
                for (int index = 0; index < members.Length; index++)
                {
                    map.Add(members[index], index);
                }

                PipelineDependency[] edges = _logicalMetadata.Dependencies.ToArray().Where(edge => map.ContainsKey(edge.Before) && map.ContainsKey(edge.After))
                    .Select(edge => new PipelineDependency(map[edge.Before], map[edge.After], edge.Condition)).ToArray();
                var plan = new CompiledPipelinePlan<CpuExecutionEnvironment>(new PipelineTemplate(members.Select(member => _logicalMetadata.Stages[member]).ToArray(), edges, _budget), budget: _budget);
                boundaries[i] = new CpuBoundaryRunner(plan, members.Select(member => logical[member]).ToArray(), members, slots.At(group.ExitStage), groups.Where(scope => group.Stages.Contains(scope.EntryStage)).ToArray());
            }
        }

        return boundaries;
    }
}
