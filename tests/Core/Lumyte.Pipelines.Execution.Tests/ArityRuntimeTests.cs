using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Direct high-arity stages retain the existing readiness, branch and workflow outcomes.</summary>
public sealed class ArityRuntimeTests
{
    /// <summary>Repeated arguments preserve positions while sharing one producer dependency and execution.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void RepeatedProducerExecutesOnce(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("repeat", new PipelineBudget { MaxStages = 3, MaxEdges = 2, MaxControls = 0 });
        int calls = 0;
        CpuValue<int> value = builder.Stage("producer", builder.Input, input =>
        {
            Interlocked.Increment(ref calls);
            return input;
        });
        CpuValue<int> output = builder.Stage("ten", value, value, value, value, value, value, value, value, value, value, static (a, b, c, d, e, f, g, h, i, j) => a + b + c + d + e + f + g + h + i + j);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(3, program.StageCount);
        using var fixture = new CpuFixture(module, mode);
        Assert.Equal(70, fixture.Wait(program.ExecuteAsync(7)));
        Assert.Equal(1, calls);
    }

    /// <summary>One pending argument blocks the join, not an independent sibling; cancellation drains started work.</summary>
    /// <param name="mode">One-worker backend.</param>
    /// <param name="cancel">Whether to cancel while the last argument is pending.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative, false)]
    [InlineData(CpuExecutionMode.ThreadPool, false)]
    [InlineData(CpuExecutionMode.Cooperative, true)]
    [InlineData(CpuExecutionMode.ThreadPool, true)]
    public void LastArgumentReadinessAndDrain(CpuExecutionMode mode, bool cancel)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("pending");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();
        int siblings = 0;
        int consumers = 0;
        CpuValue<int> delayed = builder.StageAsync("last", builder.Input, async (value, _) =>
        {
            entered.SetResult();
            await release.Task;
            return value + 1;
        });
        builder.Stage("sibling", builder.Input, value =>
        {
            Interlocked.Increment(ref siblings);
            return value;
        });
        CpuValue<int> input = builder.Input;
        CpuValue<int> output = builder.StageAsync("ten", input, input, input, input, input, input, input, input, input, delayed, (a, b, c, d, e, f, g, h, i, j, token) =>
        {
            Interlocked.Increment(ref consumers);
            return ValueTask.FromResult(a + b + c + d + e + f + g + h + i + j);
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        using var fixture = new CpuFixture(module, mode);
        ValueTask<int> result = program.ExecuteAsync(7, cancellation.Token);
        fixture.Until(() => entered.Task.IsCompleted && Volatile.Read(ref siblings) == 1);
        Assert.Equal(0, Volatile.Read(ref consumers));
        Assert.False(result.IsCompleted);
        if (cancel)
        {
            cancellation.Cancel();
            fixture.Pump();
            Assert.False(result.IsCompleted);
        }

        release.SetResult();
        fixture.Until(() => result.IsCompleted);
        if (cancel)
        {
            Assert.True(result.IsCanceled);
            Assert.ThrowsAny<OperationCanceledException>(() => CpuFixture.Read(result));
            Assert.Equal(0, consumers);
        }
        else
        {
            Assert.Equal(71, CpuFixture.Read(result));
            Assert.Equal(1, consumers);
        }
    }

    /// <summary>Async ten-input faults preserve exception identity and never classify a handler OCE as cancellation.</summary>
    /// <param name="mode">One-worker backend.</param>
    /// <param name="cancellationException">Whether the handler throws OCE.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative, false)]
    [InlineData(CpuExecutionMode.ThreadPool, false)]
    [InlineData(CpuExecutionMode.Cooperative, true)]
    [InlineData(CpuExecutionMode.ThreadPool, true)]
    public void AsyncFaultClassification(CpuExecutionMode mode, bool cancellationException)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("fault");
        using var cancellation = new CancellationTokenSource();
        Exception original = cancellationException ? new OperationCanceledException("handler") : new InvalidOperationException("handler");
        CpuValue<int> input = builder.Input;
        CpuValue<int> output = builder.StageAsync("ten", input, input, input, input, input, input, input, input, input, input, (a, b, c, d, e, f, g, h, i, j, token) =>
        {
            cancellation.Cancel();
            return ValueTask.FromException<int>(original);
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        using var fixture = new CpuFixture(module, mode);
        ValueTask<int> result = program.ExecuteAsync(7, cancellation.Token);
        fixture.Until(() => result.IsCompleted);
        Assert.True(result.IsFaulted);
        Assert.Same(original, Record.Exception(() => CpuFixture.Read(result)));
    }

    /// <summary>Nested Any lowering activates a ten-input stage only after selected successful values; child exits await unused async members.</summary>
    /// <param name="mode">One-worker backend.</param>
    /// <param name="selected">Branch selection.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative, false)]
    [InlineData(CpuExecutionMode.ThreadPool, false)]
    [InlineData(CpuExecutionMode.Cooperative, true)]
    [InlineData(CpuExecutionMode.ThreadPool, true)]
    public void NestedTemplateAnyAndAllTerminal(CpuExecutionMode mode, bool selected)
    {
        using var source = new CpuPipelineTemplateBuilder<bool>("template");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int skippedCalls = 0;
        CpuTemplateValue<int> output = source.SubPipeline("outer", source.Input, outer => outer.SubPipeline("inner", outer.Input, inner =>
        {
            CpuBranch branch = inner.Branch("branch", inner.Input);
            CpuValue<bool> decision = inner.Input;
            CpuValue<int> yes = inner.Stage("yes", decision, decision, decision, decision, decision, decision, decision, decision, decision, decision, static (a, b, c, d, e, f, g, h, i, j) => 3, branch.True);
            CpuValue<int> no = inner.StageAsync("no", decision, decision, decision, decision, decision, decision, decision, decision, decision, decision, static (a, b, c, d, e, f, g, h, i, j, token) => ValueTask.FromResult(5), branch.False);
            CpuValue<int> merged = inner.Merge("any", yes, no);
            Func<int, int, int, int, int, int, int, int, int, int, int> skippedOperation = (a, b, c, d, e, f, g, h, i, j) =>
            {
                Interlocked.Increment(ref skippedCalls);
                return a;
            };
            inner.Stage("skipped-join", yes, yes, yes, yes, yes, yes, yes, yes, yes, yes, skippedOperation, branch.False);
            inner.StageAsync("unused", inner.Input, async (value, _) =>
            {
                entered.SetResult();
                await release.Task;
                return value;
            });
            return inner.Stage("ten", merged, merged, merged, merged, merged, merged, merged, merged, merged, merged, static (a, b, c, d, e, f, g, h, i, j) => a + b + c + d + e + f + g + h + i + j);
        }));
        using CpuPipelineTemplate<bool, int> template = source.Build(output);
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<bool> builder = module.CreateBuilder<bool>("program");
        CpuValue<int> invoked = builder.Invoke("invoke", template, builder.Input);
        using CompiledCpuPipeline<bool, int> program = builder.Build(invoked);
        Assert.Equal(2, program.SubPipelines.Count);
        Assert.Equal(program.SubPipelines[0].Id, program.SubPipelines[1].ParentId);
        Assert.All(program.SubPipelines[1].Stages, stage => Assert.Contains(stage, program.SubPipelines[0].Stages));
        using var fixture = new CpuFixture(module, mode);
        ValueTask<int> result = program.ExecuteAsync(selected);
        fixture.Until(() => entered.Task.IsCompleted);
        Assert.False(result.IsCompleted);
        release.SetResult();
        Assert.Equal(selected ? 30 : 50, fixture.Wait(result));
        Assert.Equal(0, skippedCalls);
    }

    /// <summary>An already-started ten-input workflow receives the user token and must drain after cancellation.</summary>
    /// <param name="mode">One-worker backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void StartedTenInputWorkflowDrains(CpuExecutionMode mode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("started-ten");
        using var cancellation = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CpuValue<int> input = builder.Input;
        CpuValue<int> output = builder.StageAsync("ten", input, input, input, input, input, input, input, input, input, input, async (a, b, c, d, e, f, g, h, i, j, token) =>
        {
            Assert.Equal(cancellation.Token, token);
            entered.SetResult();
            await release.Task;
            return a + b + c + d + e + f + g + h + i + j;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        using var fixture = new CpuFixture(module, mode);
        ValueTask<int> result = program.ExecuteAsync(7, cancellation.Token);
        fixture.Until(() => entered.Task.IsCompleted);
        cancellation.Cancel();
        fixture.Pump();
        Assert.False(result.IsCompleted);
        release.SetResult();
        fixture.Until(() => result.IsCompleted);
        Assert.True(result.IsCanceled);
        Assert.ThrowsAny<OperationCanceledException>(() => CpuFixture.Read(result));
    }

    /// <summary>Distinct same-type arguments retain their declared order without packing nodes.</summary>
    [Fact]
    public void TenPositionsRetainOrder()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("positions");
        CpuValue<int> v1 = builder.Input;
        CpuValue<int> v2 = builder.Stage("p2", v1, static value => value + 1);
        CpuValue<int> v3 = builder.Stage("p3", v1, static value => value + 2);
        CpuValue<int> v4 = builder.Stage("p4", v1, static value => value + 3);
        CpuValue<int> v5 = builder.Stage("p5", v1, static value => value + 4);
        CpuValue<int> v6 = builder.Stage("p6", v1, static value => value + 5);
        CpuValue<int> v7 = builder.Stage("p7", v1, static value => value + 6);
        CpuValue<int> v8 = builder.Stage("p8", v1, static value => value + 7);
        CpuValue<int> v9 = builder.Stage("p9", v1, static value => value + 8);
        CpuValue<int> v10 = builder.Stage("p10", v1, static value => value + 9);
        CpuValue<string> output = builder.Stage("ten", v1, v2, v3, v4, v5, v6, v7, v8, v9, v10, static (a, b, c, d, e, f, g, h, i, j) => $"{a}|{b}|{c}|{d}|{e}|{f}|{g}|{h}|{i}|{j}");
        using CompiledCpuPipeline<int, string> program = builder.Build(output);
        Assert.Equal(11, program.StageCount);
        using var fixture = new CpuFixture(module);
        Assert.Equal("1|2|3|4|5|6|7|8|9|10", fixture.Wait(program.ExecuteAsync(1)));
    }

    /// <summary>Escaped child and reentrant template declarations cannot publish a high-arity node.</summary>
    [Fact]
    public void ClosedChildAndReentrantTemplateAreRejected()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("template");
        CpuSubPipelineBuilder<int>? escaped = null;
        CpuTemplateValue<int> input = source.Input;
        CpuTemplateValue<int> output = source.SubPipeline("child", input, child =>
        {
            escaped = child;
            Assert.Throws<InvalidOperationException>(() => source.StageAsync("reentrant", input, input, input, input, input, input, input, input, input, input, static (a, b, c, d, e, f, g, h, i, j, token) => ValueTask.FromResult(a)));
            return child.Input;
        });
        Assert.NotNull(escaped);
        CpuValue<int> closedInput = escaped.Input;
        Assert.Throws<InvalidOperationException>(() => escaped.Stage("closed", closedInput, closedInput, closedInput, closedInput, closedInput, closedInput, closedInput, closedInput, closedInput, closedInput, static (a, b, c, d, e, f, g, h, i, j) => a));
        Assert.Throws<InvalidOperationException>(() => escaped.StageAsync("closed", closedInput, closedInput, closedInput, closedInput, closedInput, closedInput, closedInput, closedInput, closedInput, closedInput, static (a, b, c, d, e, f, g, h, i, j, token) => ValueTask.FromResult(a)));
        using CpuPipelineTemplate<int, int> template = source.Build(output);
        Assert.Equal(3, template.StageCount);
        Assert.Single(template.SubPipelines);
    }
}
