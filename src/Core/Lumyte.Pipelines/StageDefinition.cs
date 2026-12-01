namespace Lumyte.Pipelines;

internal readonly record struct StageDefinition(LogicalStageKey Key, PipelineJoin Join, bool Cleanup);
