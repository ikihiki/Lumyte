namespace Lumyte.Pipelines.Execution;

/// <summary>An immutable structural completion group in one flattened CPU definition.</summary>
public sealed class CpuSubPipelineInfo
{
    internal CpuSubPipelineInfo(int id, string name, int? parentId, int entryStage, int exitStage, int[] stages, CpuSubPipelineExecutionMode executionMode = CpuSubPipelineExecutionMode.PerStage)
    {
        ExecutionMode = executionMode;
        Id = id;
        Name = name;
        ParentId = parentId;
        EntryStage = entryStage;
        ExitStage = exitStage;
        Stages = Array.AsReadOnly(stages);
    }

    /// <summary>Gets the declared dispatch mode; a containing SingleCommand group also inlines PerStage descendants.</summary>
    public CpuSubPipelineExecutionMode ExecutionMode { get; }

    /// <summary>Gets the group identity, local to this definition.</summary>
    public int Id { get; }

    /// <summary>Gets the call-site-qualified group name.</summary>
    public string Name { get; }

    /// <summary>Gets the containing group identity, or null for a top-level group.</summary>
    public int? ParentId { get; }

    /// <summary>Gets the activation entry stage.</summary>
    public int EntryStage { get; }

    /// <summary>Gets the output relay which waits for every member's terminal notification.</summary>
    public int ExitStage { get; }

    /// <summary>Gets all flattened members, including entry, exit, nested groups and lowering controls.</summary>
    public IReadOnlyList<int> Stages { get; }
}
