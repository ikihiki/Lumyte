using System.Runtime.ExceptionServices;
using System.Threading.Tasks.Sources;

namespace Lumyte.Pipelines.Execution;

internal readonly struct CpuOutcome<T>
{
    private readonly T? _value;
    private readonly ExceptionDispatchInfo? _failure;

    internal CpuOutcome(T value)
    {
        _value = value;
        _failure = null;
        Status = ValueTaskSourceStatus.Succeeded;
    }

    internal CpuOutcome(Exception failure, bool canceled)
    {
        _value = default;
        _failure = ExceptionDispatchInfo.Capture(failure);
        Status = canceled ? ValueTaskSourceStatus.Canceled : ValueTaskSourceStatus.Faulted;
    }

    internal ValueTaskSourceStatus Status { get; }

    internal T GetValue()
    {
        if (Status == ValueTaskSourceStatus.Succeeded)
        {
            return _value!;
        }

        _failure?.Throw();
        throw new InvalidOperationException("The root has no terminal logical outcome.");
    }
}
