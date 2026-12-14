using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Session publication, admission, ownership and lifecycle contracts.</summary>
public sealed class PipelineSessionTests
{
    /// <summary>Writes remain candidates until success; contexts expire and sessions stay isolated.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Fact]
    public async Task SnapshotRollbackIsolationAndResetAsync()
    {
        var layout = new PipelineStateLayoutBuilder();
        PipelineStateSlot<int> total = layout.State("total", 0);
        PipelineStateLayout definition = layout.Build();
        PipelineStateContext? saved = null;
        using var source = new CpuPipelineTemplateBuilder<PipelineStateInput<int>>("state");
        using CpuPipelineTemplate<PipelineStateInput<int>, int> template = source.Build(source.Stage("update", source.Input, value =>
        {
            saved = value.State;
            int before = value.State.Read(total);
            value.State.Write(total, before + value.Input);
            Assert.Equal(before, value.State.Read(total));
            Assert.Throws<InvalidOperationException>(() => value.State.Write(total, 99));
            Assert.Throws<ArgumentException>(() => value.State.Read(default(PipelineStateSlot<int>)));
            if (value.Input < 0)
            {
                throw new InvalidOperationException("fail");
            }

            return before + value.Input;
        }));
        var module = new CpuPipelineModule("state");
        using CpuTemplateBinding<PipelineStateInput<int>, int> binding = module.RegisterTemplate("state", template);
        using var fixture = new CpuFixture(module);
        await using var session = new PipelineSession(definition, new());
        await using var other = new PipelineSession(definition, new());
        Assert.Equal(2, fixture.Wait(session.ExecuteAsync(binding, 2)));
        Assert.Throws<InvalidOperationException>(() => saved!.Read(total));
        Assert.Throws<InvalidOperationException>(() => fixture.Wait(session.ExecuteAsync(binding, -1)));
        Assert.Equal(5, fixture.Wait(session.ExecuteAsync(binding, 3)));
        Assert.Equal(1, fixture.Wait(other.ExecuteAsync(binding, 1)));
        await session.ResetAsync();
        Assert.Equal(1, fixture.Wait(session.ExecuteAsync(binding, 1)));
    }

    /// <summary>Failed release retains ownership and retries exactly that value on disposal.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Fact]
    public async Task ReleaseRetryAndDuplicateOwnershipAsync()
    {
        int attempts = 0;
        var layout = new PipelineStateLayoutBuilder();
        PipelineStateSlot<object?> first = layout.State<object?>("first", null, value =>
        {
            if (++attempts == 1)
            {
                throw new InvalidOperationException("release");
            }

            return ValueTask.CompletedTask;
        });
        PipelineStateSlot<object?> second = layout.State<object?>("second", null, _ => ValueTask.CompletedTask);
        object owned = new();
        using var source = new CpuPipelineTemplateBuilder<PipelineStateInput<int>>("owned");
        using CpuPipelineTemplate<PipelineStateInput<int>, int> template = source.Build(source.Stage("update", source.Input, value =>
        {
            value.State.Write(first, owned);
            Assert.Throws<InvalidOperationException>(() => value.State.Write(second, owned));
            return value.Input;
        }));
        var module = new CpuPipelineModule("owned");
        using CpuTemplateBinding<PipelineStateInput<int>, int> binding = module.RegisterTemplate("owned", template);
        using var fixture = new CpuFixture(module);
        var session = new PipelineSession(layout.Build(), new() { MaxOwnedValues = 1 });
        Assert.Equal(1, fixture.Wait(session.ExecuteAsync(binding, 1)));
        await Assert.ThrowsAsync<AggregateException>(() => session.DisposeAsync().AsTask());
        Assert.Throws<ObjectDisposedException>(() => session.ExecuteAsync(binding, 2));
        await session.DisposeAsync();
        await session.DisposeAsync();
        Assert.Equal(2, attempts);
    }

    /// <summary>Admission is FIFO and bounded, cancellation does not publish a candidate.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Fact]
    public async Task BoundedFifoCancellationAndClosureAsync()
    {
        var layout = new PipelineStateLayoutBuilder();
        PipelineStateSlot<int> total = layout.State("total", 0);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var unblock = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var source = new CpuPipelineTemplateBuilder<PipelineStateInput<int>>("queue");
        using CpuPipelineTemplate<PipelineStateInput<int>, int> template = source.Build(source.StageAsync<PipelineStateInput<int>, int>("update", source.Input, async (value, _) =>
        {
            int next = value.State.Read(total) + value.Input;
            value.State.Write(total, next);
            if (value.Input == 1)
            {
                entered.SetResult();
                await unblock.Task;
            }

            return next;
        }));
        var module = new CpuPipelineModule("queue");
        using CpuTemplateBinding<PipelineStateInput<int>, int> binding = module.RegisterTemplate("queue", template);
        using var fixture = new CpuFixture(module);
        var session = new PipelineSession(layout.Build(), new() { MaxPendingRuns = 2 });
        using var cancellation = new CancellationTokenSource();
        ValueTask<int> first = session.ExecuteAsync(binding, 1, cancellation.Token);
        fixture.Until(() => entered.Task.IsCompleted);
        ValueTask<int> second = session.ExecuteAsync(binding, 2);
        Assert.Throws<InvalidOperationException>(() => session.ExecuteAsync(binding, 3));
        cancellation.Cancel();
        unblock.SetResult();
        fixture.Until(() => first.IsCompleted);
        Assert.ThrowsAny<OperationCanceledException>(() => CpuFixture.Read(first));
        Assert.Equal(2, fixture.Wait(second));
        await session.DisposeAsync();
    }

    /// <summary>Failed multi-slot runs retain both snapshots and release transferred candidates only.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Fact]
    public async Task OwnedFailureAndCapacityAsync()
    {
        int releases = 0;
        var layout = new PipelineStateLayoutBuilder();
        PipelineStateSlot<object?> owned = layout.State<object?>("owned", null, _ =>
        {
            releases++;
            return ValueTask.CompletedTask;
        });
        PipelineStateSlot<object?> overflow = layout.State<object?>("overflow", null, _ =>
        {
            releases++;
            return ValueTask.CompletedTask;
        });
        PipelineStateSlot<int> count = layout.State("count", 0);
        using var source = new CpuPipelineTemplateBuilder<PipelineStateInput<int>>("rollback");
        using CpuPipelineTemplate<PipelineStateInput<int>, int> template = source.Build(source.Stage("update", source.Input, value =>
        {
            Assert.Null(value.State.Read(owned));
            Assert.Equal(0, value.State.Read(count));
            if (value.Input == 0)
            {
                return 0;
            }

            value.State.Write(count, 100);
            value.State.Write(owned, new object());
            value.State.Write(overflow, new object());
            return 1;
        }));
        var module = new CpuPipelineModule("rollback");
        using CpuTemplateBinding<PipelineStateInput<int>, int> binding = module.RegisterTemplate("rollback", template);
        using var fixture = new CpuFixture(module);
        await using var session = new PipelineSession(layout.Build(), new() { MaxOwnedValues = 1 });
        Assert.Throws<InvalidOperationException>(() => fixture.Wait(session.ExecuteAsync(binding, 1)));
        Assert.Equal(1, releases);
        Assert.Equal(0, fixture.Wait(session.ExecuteAsync(binding, 0)));
    }

    /// <summary>Definitions freeze and options reject invalid capacities.</summary>
    [Fact]
    public void DefinitionValidation()
    {
        var layout = new PipelineStateLayoutBuilder();
        layout.State("name", 0);
        Assert.Throws<ArgumentException>(() => layout.State("name", 1));
        PipelineStateLayout definition = layout.Build();
        Assert.Throws<InvalidOperationException>(() => layout.State("late", 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PipelineSession(definition, new() { MaxPendingRuns = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PipelineSession(definition, new() { MaxOwnedValues = 0 }));
    }
}
