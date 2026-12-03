using Lumyte.Execution;

namespace Lumyte.Pipelines.Execution;

internal static class CpuCommandContext
{
    [ThreadStatic]
    private static object? _identity;

    [ThreadStatic]
    private static WorkContext? _workContext;

    internal static object? Identity => _identity;

    internal static WorkContext? WorkContext => _workContext;

    internal static void Set(object? identity, WorkContext? context)
    {
        _identity = identity;
        _workContext = context;
    }
}
