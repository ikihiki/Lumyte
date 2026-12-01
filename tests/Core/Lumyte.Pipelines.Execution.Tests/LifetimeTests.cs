using System.Threading.Tasks.Sources;
using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Real root and child reservations, shutdown continuations and exact result ownership.</summary>
public sealed class LifetimeTests
{
    /// <summary>Root rejection and child QueueFull consume execution once and return every observed reservation.</summary>
    /// <param name="childFull">Whether a child or a second root exhausts the only normal slot.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CapacityRejectionReleasesReservations(bool childFull)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> first = module.CreateBuilder<int>("first");
        CpuValue<int> output = childFull ? first.Stage("child", first.Input, value => value + 1) : first.Input;
        using CompiledCpuPipeline<int, int> program = first.Build(output);
        using CpuPipelineBuilder<int> second = module.CreateBuilder<int>("second");
        using CompiledCpuPipeline<int, int> other = second.Build(second.Input);
        using CpuPipelineBuilder<int> third = module.CreateBuilder<int>("third");
        using CompiledCpuPipeline<int, int> final = third.Build(third.Input);
        using var fixture = new CpuFixture(module, options: new ExecutionOptions { MaxInFlightRuns = 1, MaxCommands = 1 });
        ValueTask<int> result = program.ExecuteAsync(10);
        if (childFull)
        {
            fixture.Until(() => result.IsCompleted);
            Assert.Throws<ExecutionQueueFullException>(() => CpuFixture.Read(result));
        }
        else
        {
            ValueTask<int> rejected = other.ExecuteAsync(20);
            Assert.Throws<ExecutionQueueFullException>(() => CpuFixture.Read(rejected));
            Assert.Throws<InvalidOperationException>(() => other.ExecuteAsync(21));
            other.Dispose();
            Assert.Equal(10, fixture.Wait(result));
        }

        Assert.Equal(30, fixture.Wait(final.ExecuteAsync(30)));
    }

    /// <summary>Pre-cancellation and queued CancelPending preserve actual root cancellation and execute no user work.</summary>
    /// <param name="queued">Whether shutdown cancels an accepted, unentered root.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnenteredRootCancellation(bool queued)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("cancel");
        int called = 0;
        using CompiledCpuPipeline<int, int> program = builder.Build(builder.Stage("work", builder.Input, value =>
        {
            called++;
            return value;
        }));
        using var fixture = new CpuFixture(module);
        ValueTask<int> result = program.ExecuteAsync(10, queued ? default : new CancellationToken(true));
        if (queued)
        {
            ValueTask stop = fixture.Runtime.StopAsync(ShutdownMode.CancelPending);
            fixture.Until(() => stop.IsCompleted && result.IsCompleted);
            CpuFixture.Read(stop);
            Assert.Equal(ValueTaskSourceStatus.Canceled, ((IValueTaskSource<int>)program).GetStatus(0));
        }

        Assert.ThrowsAny<OperationCanceledException>(() => CpuFixture.Read(result));
        Assert.Equal(0, called);
        Assert.Throws<InvalidOperationException>(() => program.ExecuteAsync(20));
    }

    /// <summary>Started roots admit child work during either shutdown mode and complete before shutdown returns.</summary>
    /// <param name="mode">The shutdown policy.</param>
    /// <param name="cpuMode">The existing CPU scheduler.</param>
    [Theory]
    [InlineData(ShutdownMode.Drain, CpuExecutionMode.Cooperative)]
    [InlineData(ShutdownMode.CancelPending, CpuExecutionMode.Cooperative)]
    [InlineData(ShutdownMode.Drain, CpuExecutionMode.ThreadPool)]
    [InlineData(ShutdownMode.CancelPending, CpuExecutionMode.ThreadPool)]
    public void StartedRootSurvivesRuntimeShutdown(ShutdownMode mode, CpuExecutionMode cpuMode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("stop");
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int entered = 0;
        int after = 0;
        CpuValue<int> waiting = builder.StageAsync<int, int>("wait", builder.Input, async (value, _) =>
        {
            Interlocked.Exchange(ref entered, 1);
            await release.Task;
            return value + 1;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(builder.Stage("after", waiting, value =>
        {
            Interlocked.Increment(ref after);
            return value * 2;
        }));
        using var fixture = new CpuFixture(module, cpuMode);
        ValueTask<int> result = program.ExecuteAsync(10);
        fixture.Until(() => Volatile.Read(ref entered) == 1);
        ValueTask stop = fixture.Runtime.StopAsync(mode);
        fixture.Pump();
        Assert.False(stop.IsCompleted);
        Assert.False(result.IsCompleted);
        release.SetResult();
        fixture.Until(() => stop.IsCompleted && result.IsCompleted);
        CpuFixture.Read(stop);
        Assert.Equal(22, CpuFixture.Read(result));
        Assert.Equal(1, after);
    }

    /// <summary>A faulted handler cancellation exception keeps fault status and identity while an admitted sibling drains.</summary>
    /// <param name="mode">The existing CPU backend.</param>
    /// <param name="asynchronous">Whether the private handler uses the workflow endpoint.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative, false)]
    [InlineData(CpuExecutionMode.ThreadPool, false)]
    [InlineData(CpuExecutionMode.Cooperative, true)]
    [InlineData(CpuExecutionMode.ThreadPool, true)]
    public void FaultedCancellationExceptionIsNotReclassified(CpuExecutionMode mode, bool asynchronous)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("fault");
        var original = new OperationCanceledException("a handler fault, not requested cancellation");
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int entered = 0;
        builder.StageAsync<int, int>("pending", builder.Input, async (value, _) =>
        {
            Interlocked.Exchange(ref entered, 1);
            await release.Task;
            return value;
        });
        CpuValue<int> fail = asynchronous
            ? builder.StageAsync<int, int>("failure", builder.Input, (_, _) => ValueTask.FromException<int>(original))
            : builder.Stage<int, int>("failure", builder.Input, _ => throw original);
        using CompiledCpuPipeline<int, int> program = builder.Build(fail);
        using var fixture = new CpuFixture(module, mode);
        ValueTask<int> result = program.ExecuteAsync(1);
        fixture.Until(() => Volatile.Read(ref entered) == 1);
        fixture.Pump();
        Assert.False(result.IsCompleted);
        release.SetResult();
        fixture.Until(() => result.IsCompleted);
        Assert.Equal(ValueTaskSourceStatus.Faulted, ((IValueTaskSource<int>)program).GetStatus(0));
        Assert.Same(original, Assert.Throws<OperationCanceledException>(() => CpuFixture.Read(result)));
    }

    /// <summary>Caller cancellation suppresses normal successors but waits for the real asynchronous stage end.</summary>
    [Fact]
    public void CallerCancellationWaitsForStartedAsyncWork()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("caller-cancel");
        using var cancellation = new CancellationTokenSource();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int entered = 0;
        int after = 0;
        CpuValue<int> value = builder.StageAsync<int, int>("wait", builder.Input, async (input, token) =>
        {
            Assert.Equal(cancellation.Token, token);
            entered++;
            await release.Task;
            return input + 1;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(builder.Stage("after", value, input =>
        {
            after++;
            return input;
        }));
        using var fixture = new CpuFixture(module);
        ValueTask<int> result = program.ExecuteAsync(10, cancellation.Token);
        fixture.Until(() => entered == 1);
        cancellation.Cancel();
        fixture.Pump();
        Assert.False(result.IsCompleted);
        release.SetResult();
        fixture.Until(() => result.IsCompleted);
        try
        {
            Assert.True(result.IsCanceled);
            Assert.Equal(ValueTaskSourceStatus.Canceled, ((IValueTaskSource<int>)program).GetStatus(0));
        }
        finally
        {
            Assert.ThrowsAny<OperationCanceledException>(() => CpuFixture.Read(result));
        }

        Assert.Equal(0, after);
    }

    /// <summary>Disposal waits for actual result observation, not only logical completion; duplicate result reads are rejected.</summary>
    [Fact]
    public void DisposeRequiresActualRootObservation()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("lifetime");
        CompiledCpuPipeline<int, int> program = builder.Build(builder.Input);
        using var fixture = new CpuFixture(module);
        ValueTask<int> result = program.ExecuteAsync(9);
        Assert.Throws<InvalidOperationException>(() => program.Dispose());
        Assert.Throws<InvalidOperationException>(() => ((IValueTaskSource<int>)program).GetResult(0));
        fixture.Until(() => result.IsCompleted);
        Assert.Throws<InvalidOperationException>(() => program.Dispose());
        Assert.Equal(9, CpuFixture.Read(result));
        Assert.Throws<InvalidOperationException>(() => CpuFixture.Read(result));
        program.Dispose();
        program.Dispose();
        Assert.Throws<ObjectDisposedException>(() => program.ExecuteAsync(10));
    }

    /// <summary>Borrowed DTO disposables remain untouched and disposing one program leaves the runtime and another program usable.</summary>
    [Fact]
    public void BorrowedValuesAndRuntimeAreNotDisposed()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<Borrowed> first = module.CreateBuilder<Borrowed>("borrowed");
        CompiledCpuPipeline<Borrowed, Borrowed> program = first.Build(first.Input);
        using CpuPipelineBuilder<int> second = module.CreateBuilder<int>("other");
        using CompiledCpuPipeline<int, int> other = second.Build(second.Input);
        using var fixture = new CpuFixture(module);
        var value = new Borrowed();
        Assert.Same(value, fixture.Wait(program.ExecuteAsync(value)));
        program.Dispose();
        Assert.False(value.Disposed);
        Assert.Equal(ExecutionStatus.Running, fixture.Runtime.Status);
        Assert.Equal(20, fixture.Wait(other.ExecuteAsync(20)));
    }

    /// <summary>Admission before preparation consumes the one-shot claim without retaining input or requiring root observation.</summary>
    [Fact]
    public void NotRunningConsumesClaimAndAllowsDisposal()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<Borrowed> builder = module.CreateBuilder<Borrowed>("unconnected");
        CompiledCpuPipeline<Borrowed, Borrowed> program = builder.Build(builder.Input);
        var input = new Borrowed();
        ValueTask<Borrowed> result = program.ExecuteAsync(input);
        Assert.Throws<InvalidOperationException>(() => CpuFixture.Read(result));
        program.Dispose();
        Assert.False(input.Disposed);
    }

    private sealed class Borrowed : IDisposable
    {
        internal bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }
}
