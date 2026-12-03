using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Child groups have real all-terminal completion rather than merely exporting an early producer.</summary>
public sealed class SubPipelineCompletionTests
{
    /// <summary>An unused asynchronous child blocks the parent consumer but not an independent parent sibling.</summary>
    /// <param name="mode">The existing CPU backend.</param>
    /// <param name="identity">Whether the child returns its logical input directly.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative, false)]
    [InlineData(CpuExecutionMode.Cooperative, true)]
    [InlineData(CpuExecutionMode.ThreadPool, false)]
    [InlineData(CpuExecutionMode.ThreadPool, true)]
    public void ExportWaitsForUnusedChild(CpuExecutionMode mode, bool identity)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("group");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int configured = 0;
        int handlers = 0;
        int consumers = 0;
        int outside = 0;
        int earlyTerminated = 0;
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, child =>
        {
            configured++;
            child.StageAsync<int, int>("unused", child.Input, async (value, _) =>
            {
                Interlocked.Increment(ref handlers);
                entered.SetResult();
                await release.Task;
                return value;
            });
            CpuValue<int> early = identity ? child.Input : child.Stage("early", child.Input, static value => value + 1);
            child.Stage("early-observed", early, value =>
            {
                Interlocked.Increment(ref earlyTerminated);
                return value;
            });
            return early;
        });
        builder.Stage("outside", builder.Input, value =>
        {
            Interlocked.Increment(ref outside);
            return value;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(builder.Stage("consume", output, value =>
        {
            Interlocked.Increment(ref consumers);
            return value * 2;
        }));
        Assert.Equal(1, configured);
        Assert.Equal(0, handlers);
        CpuSubPipelineInfo info = Assert.Single(program.SubPipelines);
        Assert.Null(info.ParentId);
        Assert.Contains(info.EntryStage, info.Stages);
        Assert.Contains(info.ExitStage, info.Stages);
        using var fixture = new CpuFixture(module, mode);
        ValueTask<int> result = program.ExecuteAsync(10);
        fixture.Until(() => entered.Task.IsCompleted && Volatile.Read(ref outside) == 1 && Volatile.Read(ref earlyTerminated) == 1);
        fixture.Pump();
        Assert.False(result.IsCompleted);
        Assert.Equal(0, Volatile.Read(ref consumers));
        release.SetResult();
        Assert.Equal(identity ? 20 : 22, fixture.Wait(result));
        Assert.Equal(1, handlers);
        Assert.Equal(1, consumers);
    }

    /// <summary>Fault and cancellation suppress publication while all already started children drain.</summary>
    /// <param name="mode">The existing CPU backend.</param>
    /// <param name="cancel">Whether user cancellation, rather than a child fault, stops publication.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative, false)]
    [InlineData(CpuExecutionMode.Cooperative, true)]
    [InlineData(CpuExecutionMode.ThreadPool, false)]
    [InlineData(CpuExecutionMode.ThreadPool, true)]
    public void FailedGroupsDrainWithoutPublishing(CpuExecutionMode mode, bool cancel)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("failure");
        using var cancellation = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fail = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var original = new InvalidOperationException("child fault");
        int consumed = 0;
        CpuValue<int> value = builder.SubPipeline("child", builder.Input, child =>
        {
            child.StageAsync<int, int>("pending", child.Input, async (input, _) =>
            {
                entered.SetResult();
                await release.Task;
                return input;
            });
            child.StageAsync<int, int>("failure", child.Input, async (input, _) =>
            {
                await fail.Task;
                if (!cancel)
                {
                    throw original;
                }

                return input;
            });
            return child.Input;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(builder.Stage("consumer", value, input =>
        {
            Interlocked.Increment(ref consumed);
            return input;
        }));
        using var fixture = new CpuFixture(module, mode);
        ValueTask<int> result = program.ExecuteAsync(10, cancellation.Token);
        fixture.Until(() => entered.Task.IsCompleted);
        if (cancel)
        {
            cancellation.Cancel();
        }

        fail.SetResult();
        fixture.Pump();
        Assert.False(result.IsCompleted);
        Assert.Throws<InvalidOperationException>(() => program.Dispose());
        Assert.Equal(0, Volatile.Read(ref consumed));
        release.SetResult();
        fixture.Until(() => result.IsCompleted);
        if (cancel)
        {
            Assert.True(result.IsCanceled);
            Assert.ThrowsAny<OperationCanceledException>(() => CpuFixture.Read(result));
        }
        else
        {
            Assert.Same(original, Assert.Throws<InvalidOperationException>(() => CpuFixture.Read(result)));
        }

        Assert.Equal(0, consumed);
    }

    /// <summary>Nonselected groups skip every child and unused operation, and Any merges remain guarded.</summary>
    /// <param name="selected">The outer activation port.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConditionalGroupPreservesBranchAndMergeSemantics(bool selected)
    {
        int calls = 0;
        int producerCalls = 0;
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<bool> builder = module.CreateBuilder<bool>("branch");
        CpuValue<bool> producer = builder.Stage("producer", builder.Input, value =>
        {
            producerCalls++;
            return value;
        });
        CpuBranch outer = builder.Branch("outer", builder.Input);
        CpuValue<int> grouped = builder.SubPipeline(
            "child",
            producer,
            child =>
        {
            CpuBranch branch = child.Branch("branch", child.Input);
            CpuValue<int> yes = child.Stage("yes", child.Input, static _ => 7, branch.True);
            CpuValue<int> no = child.Stage("no", child.Input, static _ => 9, branch.False);
            child.Stage("unused", child.Input, value =>
            {
                calls++;
                return value;
            });
            return child.Merge("merge", yes, no);
        },
            outer.True);
        CpuValue<int> fallback = builder.Stage("fallback", builder.Input, static _ => 99, outer.False);
        using CompiledCpuPipeline<bool, int> program = builder.Build(builder.Merge("result", grouped, fallback));
        using var fixture = new CpuFixture(module);
        Assert.Equal(selected ? 7 : 99, fixture.Wait(program.ExecuteAsync(selected)));
        Assert.Equal(selected ? 1 : 0, calls);
        Assert.Equal(1, producerCalls);
    }

    /// <summary>Nested child forks remain concurrent with one CPU worker, including async binary operations.</summary>
    /// <param name="mode">The existing CPU backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void NestedForkJoinDoesNotSerializeSiblings(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("nested");
        var leftEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var rightEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CpuValue<int> output = builder.SubPipeline("outer", builder.Input, outer => outer.SubPipeline("inner", outer.Input, inner =>
        {
            CpuValue<int> left = inner.StageAsync<int, int>("left", inner.Input, async (value, _) =>
            {
                leftEntered.SetResult();
                await rightEntered.Task;
                return value + 1;
            });
            CpuValue<int> right = inner.StageAsync<int, int>("right", inner.Input, async (value, _) =>
            {
                rightEntered.SetResult();
                await leftEntered.Task;
                return value + 2;
            });
            return inner.StageAsync<int, int, int>("sum", left, right, async (a, b, _) =>
            {
                await Task.Yield();
                return a + b;
            });
        }));
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(2, program.SubPipelines.Count);
        CpuSubPipelineInfo outerInfo = program.SubPipelines[0];
        CpuSubPipelineInfo innerInfo = program.SubPipelines[1];
        Assert.Equal(outerInfo.Id, innerInfo.ParentId);
        Assert.All(innerInfo.Stages, member => Assert.Contains(member, outerInfo.Stages));
        using var fixture = new CpuFixture(module, mode);
        Assert.Equal(23, fixture.Wait(program.ExecuteAsync(10)));
    }

    /// <summary>All work imported by a child Invoke belongs to the group's terminal barrier, not only the template output producer.</summary>
    /// <param name="mode">The existing CPU backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void ChildInvokeIncludesUnusedTemplateWork(CpuExecutionMode mode)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var source = new CpuPipelineTemplateBuilder<int>("template");
        source.StageAsync<int, int>("unused", source.Input, async (value, _) =>
        {
            entered.SetResult();
            await release.Task;
            return value;
        });
        using CpuPipelineTemplate<int, int> template = source.Build(source.Input);
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("invoke");
        int consumed = 0;
        CpuValue<int> group = builder.SubPipeline("group", builder.Input, child => child.Invoke("call", template, child.Input));
        using CompiledCpuPipeline<int, int> program = builder.Build(builder.Stage("after", group, value =>
        {
            Interlocked.Increment(ref consumed);
            return value + 1;
        }));
        template.Dispose();
        using var fixture = new CpuFixture(module, mode);
        ValueTask<int> result = program.ExecuteAsync(10);
        fixture.Until(() => entered.Task.IsCompleted);
        fixture.Pump();
        Assert.Equal(0, Volatile.Read(ref consumed));
        Assert.False(result.IsCompleted);
        release.SetResult();
        Assert.Equal(11, fixture.Wait(result));
    }

    /// <summary>A skipped identity group cannot publish a default value as successful output.</summary>
    [Fact]
    public void InactiveIdentityGroupHasUnavailableOutput()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<bool> builder = module.CreateBuilder<bool>("identity");
        CpuBranch branch = builder.Branch("choose", builder.Input);
        CpuValue<bool> group = builder.SubPipeline("identity", builder.Input, child => child.Input, branch.True);
        using CompiledCpuPipeline<bool, bool> program = builder.Build(group);
        using var fixture = new CpuFixture(module);
        ValueTask<bool> result = program.ExecuteAsync(false);
        fixture.Until(() => result.IsCompleted);
        Assert.False(result.IsCanceled);
        Assert.Throws<InvalidOperationException>(() => CpuFixture.Read(result));
    }

    /// <summary>Repeated use of a group export shares one child producer rather than invoking another group.</summary>
    [Fact]
    public void RepeatedExportSharesOneChildProducer()
    {
        int calls = 0;
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("sharing");
        CpuValue<int> group = builder.SubPipeline("child", builder.Input, child =>
        {
            CpuValue<int> shared = child.Stage("shared", child.Input, value =>
            {
                calls++;
                return value + 1;
            });
            return child.Stage("binary", shared, shared, static (a, b) => a + b);
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(builder.Stage("parent-binary", group, group, static (a, b) => a + b));
        using var fixture = new CpuFixture(module);
        Assert.Equal(44, fixture.Wait(program.ExecuteAsync(10)));
        Assert.Equal(1, calls);
        Assert.Single(program.SubPipelines);
    }
}
