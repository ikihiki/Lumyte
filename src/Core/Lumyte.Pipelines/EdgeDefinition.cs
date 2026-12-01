namespace Lumyte.Pipelines;

internal readonly record struct EdgeDefinition(int Before, int After, PipelineCondition Condition);
