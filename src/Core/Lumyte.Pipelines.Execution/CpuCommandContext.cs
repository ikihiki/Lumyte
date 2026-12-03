using Lumyte.Execution;

namespace Lumyte.Pipelines.Execution;

internal static class CpuCommandContext
{
    [ThreadStatic]
    private static CpuNode? _node;

    [ThreadStatic]
    private static WorkContext? _workContext;

    internal static CpuNode? Node => _node;

    internal static WorkContext? WorkContext => _workContext;

    internal static void Set(CpuNode? node, WorkContext? context)
    {
        _node = node;
        _workContext = context;
    }
}
