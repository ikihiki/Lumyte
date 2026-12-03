using System.Diagnostics;
using Lumyte.Execution;

namespace Lumyte.Pipelines.Execution.Tests;

internal sealed class CpuFixture : IDisposable
{
    internal CpuFixture(CpuPipelineModule module, CpuExecutionMode mode = CpuExecutionMode.Cooperative, int concurrency = 1, ExecutionOptions? options = null)
    {
        Runtime = new ExecutionRuntime([module]);
        Runtime.PrepareOnCurrentHost(OwnerPlacement.Host, mode, concurrency, options ?? new ExecutionOptions());
        ValueTask start = Runtime.StartAsync();
        Until(() => start.IsCompleted);
        Read(start);
    }

    internal ExecutionRuntime Runtime { get; }

    public void Dispose()
    {
        if (Runtime.Status != ExecutionStatus.Stopped)
        {
            ValueTask stop = Runtime.StopAsync();
            Until(() => stop.IsCompleted);
            Read(stop);
        }
    }

    internal static T Read<T>(ValueTask<T> result)
    {
        if (!result.IsCompleted)
        {
            throw new InvalidOperationException("Result is not yet complete.");
        }

        return result.GetAwaiter().GetResult();
    }

    internal static void Read(ValueTask result)
    {
        if (!result.IsCompleted)
        {
            throw new InvalidOperationException("Operation is not yet complete.");
        }

        result.GetAwaiter().GetResult();
    }

    internal static void Read(Task result)
    {
        if (!result.IsCompleted)
        {
            throw new InvalidOperationException("Task is not yet complete.");
        }

        result.GetAwaiter().GetResult();
    }

    internal void Pump()
    {
        Runtime.PumpJobs(32, TimeSpan.FromMilliseconds(2));
        Runtime.PumpHostLifecycle(32, TimeSpan.FromMilliseconds(2));
    }

    internal void Until(Func<bool> done)
    {
        long started = Stopwatch.GetTimestamp();
        while (!done())
        {
            Pump();
            if (Stopwatch.GetElapsedTime(started) > TimeSpan.FromSeconds(10))
            {
                throw new TimeoutException("CPU pipeline did not finish.");
            }

            Thread.Sleep(1);
        }
    }

    internal T Wait<T>(ValueTask<T> result)
    {
        Until(() => result.IsCompleted);
        return Read(result);
    }
}
