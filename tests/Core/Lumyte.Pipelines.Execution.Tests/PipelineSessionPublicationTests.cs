using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Publication ordering and exclusive ownership regression coverage.</summary>
public sealed class PipelineSessionPublicationTests
{
    /// <summary>Successful publication changes all written slots and preserves untouched slots.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Fact]
    public async Task MultiSlotPublicationPreservesUnchangedAsync()
    {
        var layout = new PipelineStateLayoutBuilder();
        PipelineStateSlot<int> first = layout.State("first", 1);
        PipelineStateSlot<int> second = layout.State("second", 2);
        object sentinel = new();
        PipelineStateSlot<object> unchanged = layout.State("unchanged", sentinel);
        using var source = new CpuPipelineTemplateBuilder<PipelineStateInput<bool>>("multi");
        using CpuPipelineTemplate<PipelineStateInput<bool>, int> template = source.Build(source.Stage("update", source.Input, value =>
        {
            Assert.Same(sentinel, value.State.Read(unchanged));
            if (value.Input)
            {
                value.State.Write(first, 10);
                value.State.Write(second, 20);
                Assert.Equal(1, value.State.Read(first));
                Assert.Equal(2, value.State.Read(second));
            }

            return value.State.Read(first) + value.State.Read(second);
        }));
        var module = new CpuPipelineModule("multi");
        using CpuTemplateBinding<PipelineStateInput<bool>, int> binding = module.RegisterTemplate("multi", template);
        using var fixture = new CpuFixture(module);
        await using var session = new PipelineSession(layout.Build(), new());
        Assert.Equal(3, fixture.Wait(session.ExecuteAsync(binding, true)));
        Assert.Equal(30, fixture.Wait(session.ExecuteAsync(binding, false)));
        await session.ResetAsync();
        Assert.Equal(3, fixture.Wait(session.ExecuteAsync(binding, false)));
    }

    /// <summary>A failed old-value release cannot undo publication or free ownership capacity.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Fact]
    public async Task OldReleaseFailurePreservesCommitAndCapacityAsync()
    {
        object old = new();
        object current = new();
        object rejected = new();
        int oldAttempts = 0;
        int currentReleases = 0;
        bool allowRelease = false;
        var layout = new PipelineStateLayoutBuilder();
        PipelineStateSlot<object?> slot = layout.State<object?>("owned", null, value =>
        {
            if (ReferenceEquals(value, old))
            {
                oldAttempts++;
                if (!allowRelease)
                {
                    throw new InvalidOperationException("old release");
                }
            }
            else
            {
                Assert.Same(current, value);
                currentReleases++;
            }

            return ValueTask.CompletedTask;
        });
        using var source = new CpuPipelineTemplateBuilder<PipelineStateInput<int>>("retire");
        using CpuPipelineTemplate<PipelineStateInput<int>, int> template = source.Build(source.Stage("update", source.Input, value =>
        {
            if (value.Input == 0)
            {
                value.State.Write(slot, old);
            }
            else if (value.Input == 1)
            {
                Assert.Same(old, value.State.Read(slot));
                value.State.Write(slot, current);
            }
            else
            {
                Assert.Same(current, value.State.Read(slot));
                Assert.Throws<InvalidOperationException>(() => value.State.Write(slot, rejected));
            }

            return value.Input;
        }));
        var module = new CpuPipelineModule("retire");
        using CpuTemplateBinding<PipelineStateInput<int>, int> binding = module.RegisterTemplate("retire", template);
        using var fixture = new CpuFixture(module);
        await using var session = new PipelineSession(layout.Build(), new() { MaxOwnedValues = 2 });
        Assert.Equal(0, fixture.Wait(session.ExecuteAsync(binding, 0)));
        Assert.Throws<AggregateException>(() => fixture.Wait(session.ExecuteAsync(binding, 1)));
        Assert.Throws<AggregateException>(() => fixture.Wait(session.ExecuteAsync(binding, 2)));
        allowRelease = true;
        Assert.Equal(2, fixture.Wait(session.ExecuteAsync(binding, 2)));
        Assert.Equal(3, oldAttempts);
        await session.ResetAsync();
        Assert.Equal(1, currentReleases);
        Assert.Equal(3, oldAttempts);
    }

    /// <summary>Cancellation after publication does not roll back the committed snapshot.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Fact]
    public async Task CancellationAfterPublicationKeepsCommitAsync()
    {
        var releaseEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseContinue = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        object old = new();
        object current = new();
        var layout = new PipelineStateLayoutBuilder();
        PipelineStateSlot<object?> slot = layout.State<object?>("owned", null, async value =>
        {
            if (ReferenceEquals(value, old))
            {
                releaseEntered.SetResult();
                await releaseContinue.Task;
            }
        });
        using var source = new CpuPipelineTemplateBuilder<PipelineStateInput<int>>("cancel");
        using CpuPipelineTemplate<PipelineStateInput<int>, object?> template = source.Build(source.Stage("update", source.Input, value =>
        {
            object? before = value.State.Read(slot);
            if (value.Input < 2)
            {
                value.State.Write(slot, value.Input == 0 ? old : current);
            }

            return before;
        }));
        var module = new CpuPipelineModule("cancel");
        using CpuTemplateBinding<PipelineStateInput<int>, object?> binding = module.RegisterTemplate("cancel", template);
        using var fixture = new CpuFixture(module);
        await using var session = new PipelineSession(layout.Build(), new());
        Assert.Null(fixture.Wait(session.ExecuteAsync(binding, 0)));
        using var cancellation = new CancellationTokenSource();
        ValueTask<object?> committing = session.ExecuteAsync(binding, 1, cancellation.Token);
        fixture.Until(() => releaseEntered.Task.IsCompleted);
        cancellation.Cancel();
        releaseContinue.SetResult();
        Assert.Same(old, fixture.Wait(committing));
        Assert.Same(current, fixture.Wait(session.ExecuteAsync(binding, 2)));
    }

    /// <summary>Concurrent sessions can transfer the same identity to exactly one owner.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Fact]
    public async Task ConcurrentCrossSessionTransferHasOneWinnerAsync()
    {
        object shared = new();
        int releases = 0;
        var layout = new PipelineStateLayoutBuilder();
        PipelineStateSlot<object?> slot = layout.State<object?>("owned", null, _ =>
        {
            Interlocked.Increment(ref releases);
            return ValueTask.CompletedTask;
        });
        int arrived = 0;
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var source = new CpuPipelineTemplateBuilder<PipelineStateInput<int>>("race");
        using CpuPipelineTemplate<PipelineStateInput<int>, int> template = source.Build(source.StageAsync<PipelineStateInput<int>, int>("update", source.Input, async (value, _) =>
        {
            if (Interlocked.Increment(ref arrived) == 2)
            {
                ready.SetResult();
            }

            await ready.Task;
            return await Task.Run(() =>
            {
                value.State.Write(slot, shared);
                return value.Input;
            });
        }));
        var module = new CpuPipelineModule("race");
        using CpuTemplateBinding<PipelineStateInput<int>, int> binding = module.RegisterTemplate("race", template);
        using var fixture = new CpuFixture(module);
        var otherModule = new CpuPipelineModule("other-race");
        using CpuTemplateBinding<PipelineStateInput<int>, int> otherBinding = otherModule.RegisterTemplate("other-race", template);
        using var otherFixture = new CpuFixture(otherModule);
        PipelineStateLayout definition = layout.Build();
        await using var first = new PipelineSession(definition, new());
        await using var second = new PipelineSession(definition, new());
        Task<int> left = first.ExecuteAsync(binding, 1).AsTask();
        Task<int> right = second.ExecuteAsync(otherBinding, 2).AsTask();
        fixture.Until(() =>
        {
            otherFixture.Pump();
            return left.IsCompleted && right.IsCompleted;
        });
        Assert.Equal(1, new[] { left, right }.Count(task => task.IsCompletedSuccessfully));
        Task<int> failed = left.IsFaulted ? left : right;
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await failed);
        Assert.Equal(0, releases);
        await first.DisposeAsync();
        await second.DisposeAsync();
        Assert.Equal(1, releases);
    }
}
