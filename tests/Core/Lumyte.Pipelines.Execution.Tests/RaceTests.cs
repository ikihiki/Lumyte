using System.Threading.Tasks.Sources;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Submission, first-fault and cancellation races retain actual admitted work lifetimes.</summary>
public sealed class RaceTests
{
    /// <summary>Started synchronous work keeps its side effects even if it requests cancellation before returning.</summary>
    [Fact]
    public void StartedSyncCancellationDoesNotDiscardExecution()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("sync-cancel");
        using var cancellation = new CancellationTokenSource();
        int completed = 0;
        CpuValue<int> output = builder.Stage("sync", builder.Input, value =>
        {
            cancellation.Cancel();
            completed = value + 1;
            return completed;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        using var fixture = new CpuFixture(module);
        ValueTask<int> result = program.ExecuteAsync(10, cancellation.Token);
        fixture.Until(() => result.IsCompleted);
        Assert.Equal(11, completed);
        Assert.ThrowsAny<OperationCanceledException>(() => CpuFixture.Read(result));
    }

    /// <summary>Simultaneous faults after requested cancellation return one original exception, never an aggregate or fabricated cancellation.</summary>
    [Fact]
    public void RacingFaultsWinOverRequestedCancellation()
    {
        for (int iteration = 0; iteration < 12; iteration++)
        {
            var module = new CpuPipelineModule("cpu");
            using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("fault-race");
            using var cancellation = new CancellationTokenSource();
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            int entered = 0;
            var first = new OperationCanceledException("original stage fault");
            var second = new InvalidOperationException("other original stage fault");
            CpuValue<int> selected = builder.StageAsync<int, int>("first", builder.Input, async (_, _) =>
            {
                Interlocked.Increment(ref entered);
                await release.Task;
                throw first;
            });
            builder.StageAsync<int, int>("second", builder.Input, async (_, _) =>
            {
                Interlocked.Increment(ref entered);
                await release.Task;
                throw second;
            });
            using CompiledCpuPipeline<int, int> program = builder.Build(selected);
            using var fixture = new CpuFixture(module, Lumyte.Execution.CpuExecutionMode.ThreadPool, 3);
            ValueTask<int> result = program.ExecuteAsync(10, cancellation.Token);
            fixture.Until(() => Volatile.Read(ref entered) == 2);
            cancellation.Cancel();
            Assert.False(result.IsCompleted);
            release.SetResult();
            fixture.Until(() => result.IsCompleted);
            Assert.Equal(ValueTaskSourceStatus.Faulted, ((IValueTaskSource<int>)program).GetStatus(0));
            Exception? actual = Record.Exception(() => CpuFixture.Read(result));
            Assert.True(ReferenceEquals(actual, first) || ReferenceEquals(actual, second));
        }
    }

    /// <summary>Dispose and Execute have one atomic winner; an accepted root must still be observed.</summary>
    [Fact]
    public void DisposeAndExecuteAreAtomic()
    {
        var module = new CpuPipelineModule("cpu");
        var programs = new List<CompiledCpuPipeline<int, int>>();
        for (int i = 0; i < 24; i++)
        {
            using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("p" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            programs.Add(builder.Build(builder.Input));
        }

        using var fixture = new CpuFixture(module);
        foreach (CompiledCpuPipeline<int, int> program in programs)
        {
            ValueTask<int>? accepted = null;
            Parallel.Invoke(
                () =>
                {
                    try
                    {
                        accepted = program.ExecuteAsync(10);
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                },
                () =>
                {
                    try
                    {
                        program.Dispose();
                    }
                    catch (InvalidOperationException)
                    {
                    }
                });
            if (accepted is { } result)
            {
                Assert.Equal(10, fixture.Wait(result));
                program.Dispose();
            }

            Assert.Throws<ObjectDisposedException>(() => program.ExecuteAsync(11));
        }
    }

    /// <summary>No selected branch value causes an explicit unavailable-output fault, never a default value.</summary>
    [Fact]
    public void MergeWithNoAvailableCandidateIsUnavailable()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<bool> builder = module.CreateBuilder<bool>("empty-merge");
        CpuBranch branch = builder.Branch("decision", builder.Input);
        CpuValue<int> left = builder.Stage("left", builder.Input, _ => 1, branch.True);
        CpuValue<int> right = builder.Stage("right", builder.Input, _ => 2, branch.True);
        using CompiledCpuPipeline<bool, int> program = builder.Build(builder.Merge("merge", left, right));
        using var fixture = new CpuFixture(module);
        ValueTask<int> result = program.ExecuteAsync(false);
        fixture.Until(() => result.IsCompleted);
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => CpuFixture.Read(result));
        Assert.Contains("unavailable", error.Message, StringComparison.Ordinal);
    }
}
