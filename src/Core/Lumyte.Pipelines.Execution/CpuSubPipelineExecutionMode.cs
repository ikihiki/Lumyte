namespace Lumyte.Pipelines.Execution;

/// <summary>Selects how a private child graph dispatches its CPU operations.</summary>
public enum CpuSubPipelineExecutionMode
{
    /// <summary>Dispatch each operation through its own Execution endpoint.</summary>
    PerStage = 0,

    /// <summary>Run the synchronous child body inside one Execution CPU command.</summary>
    SingleCommand = 1,
}
