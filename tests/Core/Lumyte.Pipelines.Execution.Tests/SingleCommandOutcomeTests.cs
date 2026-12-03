using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Inline child work retains actual Execution-source fault, cancellation and drain behavior.</summary>
public sealed class SingleCommandOutcomeTests
{
    /// <summary>Faults stop pending inline work and preserve the same exception, including OCE despite user cancellation.</summary>
    /// <param name="mode">Backend.</param>
    /// <param name="oce">Whether the original fault is OCE.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative, false)]
    [InlineData(CpuExecutionMode.ThreadPool, false)]
    [InlineData(CpuExecutionMode.Cooperative, true)]
    [InlineData(CpuExecutionMode.ThreadPool, true)]
    public void OriginalFaultWins(CpuExecutionMode mode, bool oce)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("fault");
        using var cancellation = new CancellationTokenSource();
        Exception original = oce ? new OperationCanceledException("original") : new InvalidOperationException("original");
        int later = 0;
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<int> fault = child.Stage<int, int>("fault", child.Input, _ =>
            {
                cancellation.Cancel();
                throw original;
            });
            return child.Stage("later", fault, value =>
            {
                Interlocked.Increment(ref later);
                return value;
            });
        };
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        ValueTask<int> result = program.ExecuteAsync(7, cancellation.Token);
        fixture.Until(() => result.IsCompleted);
        Assert.True(result.IsFaulted);
        Assert.Same(original, Record.Exception(() => CpuFixture.Read(result)));
        Assert.Equal(0, later);
    }

    /// <summary>Cancellation before entry runs nothing; cancellation during a sync operation finishes it and suppresses subsequent logical work.</summary>
    /// <param name="mode">Backend.</param>
    /// <param name="beforeEntry">Cancel before root admission.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative, false)]
    [InlineData(CpuExecutionMode.ThreadPool, false)]
    [InlineData(CpuExecutionMode.Cooperative, true)]
    [InlineData(CpuExecutionMode.ThreadPool, true)]
    public void CancellationCheckpoints(CpuExecutionMode mode, bool beforeEntry)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("cancel");
        using var cancellation = new CancellationTokenSource();
        int completed = 0;
        int later = 0;
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<int> first = child.Stage("first", child.Input, value =>
            {
                cancellation.Cancel();
                Interlocked.Increment(ref completed);
                return value;
            });
            return child.Stage("later", first, value =>
            {
                Interlocked.Increment(ref later);
                return value;
            });
        };
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        if (beforeEntry)
        {
            cancellation.Cancel();
        }

        ValueTask<int> result = program.ExecuteAsync(7, cancellation.Token);
        fixture.Until(() => result.IsCompleted);
        Assert.True(result.IsCanceled);
        Assert.ThrowsAny<OperationCanceledException>(() => CpuFixture.Read(result));
        Assert.Equal(beforeEntry ? 0 : 1, completed);
        Assert.Equal(0, later);
    }

    /// <summary>A started synchronous command keeps its actual root reservation until it returns and the result is observed.</summary>
    [Fact]
    public void StartedCommandDrainsBeforeDisposal()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("drain");
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var cancellation = new CancellationTokenSource();
        int later = 0;
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<int> first = child.Stage("wait", child.Input, value =>
            {
                entered.Set();
                if (!release.Wait(TimeSpan.FromSeconds(5)))
                {
                    throw new TimeoutException("Test did not release the synchronous operation.");
                }

                return value;
            });
            return child.Stage("later", first, value =>
            {
                Interlocked.Increment(ref later);
                return value;
            });
        };
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        using var fixture = new CpuFixture(module, CpuExecutionMode.ThreadPool, 3);
        ValueTask<int> result = program.ExecuteAsync(7, cancellation.Token);
        try
        {
            fixture.Until(() => entered.IsSet);
            cancellation.Cancel();
            fixture.Pump();
            Assert.False(result.IsCompleted);
            Assert.Throws<InvalidOperationException>(() => program.Dispose());
        }
        finally
        {
            release.Set();
        }

        fixture.Until(() => result.IsCompleted);
        Assert.Throws<InvalidOperationException>(() => program.Dispose());
        Assert.ThrowsAny<OperationCanceledException>(() => CpuFixture.Read(result));
        Assert.Equal(0, later);
    }

    /// <summary>A fault reported by an outside sibling suppresses the next private inline stage while preserving that original fault.</summary>
    [Fact]
    public void SiblingFaultStopsPendingInlineWork()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("sibling-fault");
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var original = new InvalidOperationException("sibling");
        CpuBoundaryRunner? command = null;
        int later = 0;
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<int> first = child.Stage("wait", child.Input, value =>
            {
                Volatile.Write(ref command, Assert.IsType<CpuBoundaryRunner>(CpuCommandContext.Identity));
                entered.Set();
                if (!release.Wait(TimeSpan.FromSeconds(5)))
                {
                    throw new TimeoutException("Test did not release the child command.");
                }

                return value;
            });
            return child.Stage("later", first, value =>
            {
                Interlocked.Increment(ref later);
                return value;
            });
        };
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);
        builder.Stage<int, int>("sibling", builder.Input, _ =>
        {
            if (!entered.Wait(TimeSpan.FromSeconds(5)))
            {
                throw new TimeoutException("The child did not start.");
            }

            throw original;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        using var fixture = new CpuFixture(module, CpuExecutionMode.ThreadPool, 3);
        ValueTask<int> result = program.ExecuteAsync(7);
        try
        {
            fixture.Until(() => Volatile.Read(ref command)?.IsStopping == true);
            Assert.False(result.IsCompleted);
        }
        finally
        {
            release.Set();
        }

        fixture.Until(() => result.IsCompleted);
        Assert.True(result.IsFaulted);
        Assert.Same(original, Record.Exception(() => CpuFixture.Read(result)));
        Assert.Equal(0, later);
    }

    /// <summary>Execution CancelPending drains an already-started command; its internal body is not queued runtime work.</summary>
    [Fact]
    public void RuntimeShutdownDrainsStartedCommandBody()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("shutdown");
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        int later = 0;
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<int> first = child.Stage("wait", child.Input, value =>
            {
                entered.Set();
                if (!release.Wait(TimeSpan.FromSeconds(5)))
                {
                    throw new TimeoutException("Test did not release the child command.");
                }

                return value;
            });
            return child.Stage("later", first, value =>
            {
                Interlocked.Increment(ref later);
                return value + 1;
            });
        };
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        using var fixture = new CpuFixture(module, CpuExecutionMode.ThreadPool, 3);
        ValueTask<int> result = program.ExecuteAsync(7);
        fixture.Until(() => entered.IsSet);
        ValueTask stop = fixture.Runtime.StopAsync(ShutdownMode.CancelPending);
        try
        {
            fixture.Pump();
            Assert.False(result.IsCompleted);
            Assert.False(stop.IsCompleted);
        }
        finally
        {
            release.Set();
        }

        Assert.Equal(8, fixture.Wait(result));
        fixture.Until(() => stop.IsCompleted);
        CpuFixture.Read(stop);
        Assert.Equal(1, later);
    }
}
