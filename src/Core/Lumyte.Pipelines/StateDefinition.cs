namespace Lumyte.Pipelines;

internal sealed record StateDefinition(Type Type, object? Initial, Func<object?, ValueTask>? Release);
