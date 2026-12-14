namespace Lumyte.Pipelines;
/// <summary>Combines ordinary input with execution-local state access.</summary>
/// <typeparam name="T">The value type.</typeparam>
public readonly record struct PipelineStateInput<T>(T Input, PipelineStateContext State);
