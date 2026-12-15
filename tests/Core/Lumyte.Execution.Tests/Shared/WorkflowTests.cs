using System.Threading.Tasks.Sources;
using Xunit;

namespace Lumyte.Execution.Tests;

/// <summary>Checks async workflow scheduling, completion ownership, and shutdown.</summary>
public sealed partial class WorkflowTests
{
    private static void NestedWorkflowAndOwnerCommandsDoNotDeadlock(CpuExecutionMode mode, OwnerPlacement placement)
    {
        using var fixture = new WorkflowFixture(mode, placement);
        fixture.Module.Handler = async (value, _) =>
        {
            if (value == 1)
            {
                return await fixture.Module.Port.ExecuteAsync(2);
            }

            int cpu = await fixture.Module.Cpu.ExecuteAsync(value);
            return await fixture.Module.Owner.ExecuteAsync(cpu);
        };

        Assert.Equal(8, fixture.Wait(fixture.Module.Port.ExecuteAsync(1)));
        Assert.Equal(2, fixture.Module.Commands);
        if (placement == OwnerPlacement.Dedicated)
        {
            Assert.NotEqual(Environment.CurrentManagedThreadId, fixture.Module.OwnerThread);
        }
    }

    private sealed class SingleResultSource : IValueTaskSource<int>
    {
        private ManualResetValueTaskSourceCore<int> _source;

        internal int Observations { get; private set; }

        public int GetResult(short token)
        {
            Observations++;
            Assert.Equal(1, Observations);
            return _source.GetResult(token);
        }

        public ValueTaskSourceStatus GetStatus(short token) => _source.GetStatus(token);

        public void OnCompleted(Action<object?> continuation, object? state, short token, ValueTaskSourceOnCompletedFlags flags) => _source.OnCompleted(continuation, state, token, flags);

        internal void Complete(int result) => _source.SetResult(result);

        internal void Fail(Exception error) => _source.SetException(error);
    }
}
