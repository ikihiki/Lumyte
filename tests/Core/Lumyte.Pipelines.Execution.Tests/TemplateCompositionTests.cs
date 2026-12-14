using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Typed immutable definitions produce fresh state and independently remapped calls.</summary>
public sealed class TemplateCompositionTests
{
    /// <summary>Two calls are independent while repeated output handles share their producer.</summary>
    /// <param name="mode">The existing CPU backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void NestedInvocationsAndSharing(CpuExecutionMode mode)
    {
        int calls = 0;
        using var source = new CpuPipelineTemplateBuilder<int>("increment");
        CpuTemplateValue<int> next = source.Stage("next", source.Input, value =>
        {
            Interlocked.Increment(ref calls);
            return value + 1;
        });
        using CpuPipelineTemplate<int, int> template = source.Build(next);
        using var nested = new CpuPipelineTemplateBuilder<int>("nested");
        CpuTemplateValue<int> nestedCall = nested.Invoke("inner", template, nested.Input);
        using CpuPipelineTemplate<int, int> outer = nested.Build(nestedCall);
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("twice");
        CpuValue<int> left = builder.Invoke("left", outer, builder.Input);
        CpuValue<int> right = builder.Invoke("right", outer, builder.Input);
        CpuValue<int> shared = builder.Stage("shared", left, left, static (a, b) => a + b);
        using CompiledCpuPipeline<int, int> program = builder.Build(builder.Stage("sum", shared, right, static (a, b) => a + b));
        template.Dispose();
        outer.Dispose();
        Assert.Equal(0, calls);
        using var fixture = new CpuFixture(module, mode);
        Assert.Equal(12, fixture.Wait(program.ExecuteAsync(3)));
        Assert.Equal(2, calls);
    }

    /// <summary>Activation guards cover unused side effects, Any merges, nested and identity calls.</summary>
    /// <param name="selected">Whether the outer invocation is active.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConditionalInvocationGatesEveryNode(bool selected)
    {
        int effects = 0;
        int inputCalls = 0;
        using var definition = new CpuPipelineTemplateBuilder<bool>("branch");
        CpuBranch inner = definition.Branch("choice", definition.Input);
        CpuTemplateValue<int> yes = definition.Stage("yes", definition.Input, static _ => 7, inner.True);
        CpuTemplateValue<int> no = definition.Stage("no", definition.Input, static _ => 9, inner.False);
        definition.Stage("unused", definition.Input, value =>
        {
            effects++;
            return value;
        });
        using CpuPipelineTemplate<bool, int> template = definition.Build(definition.Merge("merge", yes, no));
        using var identitySource = new CpuPipelineTemplateBuilder<bool>("identity");
        using CpuPipelineTemplate<bool, bool> identity = identitySource.Build(identitySource.Input);
        using var nested = new CpuPipelineTemplateBuilder<bool>("nested");
        using CpuPipelineTemplate<bool, int> outer = nested.Build(nested.Invoke("call", template, nested.Input));
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<bool> builder = module.CreateBuilder<bool>("conditional");
        CpuValue<bool> unconditional = builder.Stage("producer", builder.Input, value =>
        {
            inputCalls++;
            return value;
        });
        CpuBranch branch = builder.Branch("choose", builder.Input);
        CpuValue<bool> relayed = builder.Invoke("identity", identity, unconditional, branch.True);
        CpuValue<int> active = builder.Invoke("active", outer, relayed, branch.True);
        CpuValue<int> inactive = builder.Stage("fallback", builder.Input, static _ => 99, branch.False);
        using CompiledCpuPipeline<bool, int> program = builder.Build(builder.Merge("result", active, inactive));
        using var fixture = new CpuFixture(module);
        Assert.Equal(selected ? 7 : 99, fixture.Wait(program.ExecuteAsync(selected)));
        Assert.Equal(selected ? 1 : 0, effects);
        Assert.Equal(1, inputCalls);
    }

    /// <summary>Template stage overloads retain heterogeneous values and genuine asynchronous completion.</summary>
    /// <param name="mode">The existing CPU backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void RegisteredAsyncBinaryInstancesAreIsolated(CpuExecutionMode mode)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var source = new CpuPipelineTemplateBuilder<int>("async");
        CpuTemplateValue<int> delayed = source.StageAsync<int, int>("delay", source.Input, async (value, token) =>
        {
            if (value == 10)
            {
                entered.SetResult();
                return await release.Task.WaitAsync(token);
            }

            return value;
        });
        CpuTemplateValue<string> label = source.Stage("label", source.Input, static value => "n=" + value);
        CpuTemplateValue<string> output = source.StageAsync<int, string, string>("join", delayed, label, async (value, text, _) =>
        {
            await Task.Yield();
            return text + ":" + value;
        });
        using CpuPipelineTemplate<int, string> template = source.Build(output);
        var module = new CpuPipelineModule("cpu");
        using CpuTemplateBinding<int, string> binding = module.RegisterTemplate("async", template, new CpuTemplateOptions { MaxInstances = 2 });
        template.Dispose();
        using var fixture = new CpuFixture(module, mode);
        using CompiledCpuPipeline<int, string> first = binding.CreateInstance();
        using CompiledCpuPipeline<int, string> second = binding.CreateInstance();
        ValueTask<string> pending = first.ExecuteAsync(10);
        fixture.Until(() => entered.Task.IsCompleted);
        Assert.Equal("n=20:20", fixture.Wait(second.ExecuteAsync(20)));
        Assert.False(pending.IsCompleted);
        release.SetResult(11);
        Assert.Equal("n=10:11", fixture.Wait(pending));
    }

    /// <summary>Independent binding instances preserve cancellation and faulted cancellation exception status.</summary>
    [Fact]
    public void InstanceOutcomesDoNotCross()
    {
        var original = new OperationCanceledException("faulted domain outcome");
        using var source = new CpuPipelineTemplateBuilder<int>("outcomes");
        using CpuPipelineTemplate<int, int> template = source.Build(source.Stage("work", source.Input, value => value == 1 ? throw original : value + 1));
        var module = new CpuPipelineModule("cpu");
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("outcomes", template, new CpuTemplateOptions { MaxInstances = 3 });
        using var fixture = new CpuFixture(module);
        using CompiledCpuPipeline<int, int> faulted = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> canceled = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> success = binding.CreateInstance();
        ValueTask<int> failure = faulted.ExecuteAsync(1);
        ValueTask<int> cancellation = canceled.ExecuteAsync(9, new CancellationToken(true));
        fixture.Until(() => failure.IsCompleted && cancellation.IsCompleted);
        Assert.False(failure.IsCanceled);
        Assert.Same(original, Assert.Throws<OperationCanceledException>(() => CpuFixture.Read(failure)));
        Assert.True(cancellation.IsCanceled);
        Assert.ThrowsAny<OperationCanceledException>(() => CpuFixture.Read(cancellation));
        Assert.Equal(21, fixture.Wait(success.ExecuteAsync(20)));
    }

    /// <summary>No internal operation begins while an outer branch decision is pending, even after its input producer completes.</summary>
    /// <param name="selected">The eventual activation.</param>
    /// <param name="mode">The existing CPU backend.</param>
    [Theory]
    [InlineData(false, CpuExecutionMode.Cooperative)]
    [InlineData(true, CpuExecutionMode.Cooperative)]
    [InlineData(false, CpuExecutionMode.ThreadPool)]
    [InlineData(true, CpuExecutionMode.ThreadPool)]
    public void DeferredActivationGatesAllOperations(bool selected, CpuExecutionMode mode)
    {
        int effects = 0;
        int produced = 0;
        using var source = new CpuPipelineTemplateBuilder<int>("guarded");
        CpuTemplateValue<int> output = source.Stage("work", source.Input, value =>
        {
            Interlocked.Increment(ref effects);
            return value + 1;
        });
        source.Stage("unused", source.Input, value =>
        {
            Interlocked.Increment(ref effects);
            return value;
        });
        using CpuPipelineTemplate<int, int> template = source.Build(output);
        var decision = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("outer");
        CpuValue<bool> ready = builder.StageAsync<int, bool>("decision", builder.Input, async (_, _) =>
        {
            entered.SetResult();
            return await decision.Task;
        });
        CpuValue<int> producer = builder.Stage("producer", builder.Input, value =>
        {
            Interlocked.Increment(ref produced);
            return value;
        });
        CpuBranch branch = builder.Branch("branch", ready);
        CpuValue<int> active = builder.Invoke("active", template, producer, branch.True);
        CpuValue<int> fallback = builder.Stage("fallback", builder.Input, static _ => 99, branch.False);
        using CompiledCpuPipeline<int, int> program = builder.Build(builder.Merge("output", active, fallback));
        using var fixture = new CpuFixture(module, mode);
        ValueTask<int> result = program.ExecuteAsync(10);
        fixture.Until(() => entered.Task.IsCompleted && Volatile.Read(ref produced) == 1);
        fixture.Pump();
        Assert.Equal(0, Volatile.Read(ref effects));
        Assert.False(result.IsCompleted);
        decision.SetResult(selected);
        Assert.Equal(selected ? 11 : 99, fixture.Wait(result));
        Assert.Equal(selected ? 2 : 0, effects);
    }

    /// <summary>An unused Any merge with no available candidate remains skipped inside an active invocation.</summary>
    [Fact]
    public void UnavailableInternalMergePropagatesSkip()
    {
        int effects = 0;
        using var source = new CpuPipelineTemplateBuilder<bool>("skipped-merge");
        CpuBranch branch = source.Branch("branch", source.Input);
        CpuTemplateValue<int> left = source.Stage("left", source.Input, static _ => 1, branch.True);
        CpuTemplateValue<int> right = source.Stage("right", source.Input, static _ => 2, branch.True);
        CpuTemplateValue<int> merge = source.Merge("unavailable", left, right);
        source.Stage("must-skip", merge, value =>
        {
            effects++;
            return value;
        });
        using CpuPipelineTemplate<bool, bool> template = source.Build(source.Input);
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<bool> builder = module.CreateBuilder<bool>("invoke");
        using CompiledCpuPipeline<bool, bool> program = builder.Build(builder.Invoke("call", template, builder.Input));
        using var fixture = new CpuFixture(module);
        Assert.False(fixture.Wait(program.ExecuteAsync(false)));
        Assert.Equal(0, effects);
    }

    /// <summary>Tuple input and output preserve typed schemas without object-array argument transport.</summary>
    [Fact]
    public void TupleInputsAndOutputsStayTyped()
    {
        using var source = new CpuPipelineTemplateBuilder<(int Number, string Label)>("tuple");
        CpuTemplateValue<int> number = source.Stage("number", source.Input, static value => value.Number);
        CpuTemplateValue<string> label = source.Stage("label", source.Input, static value => value.Label);
        using CpuPipelineTemplate<(int Number, string Label), (int Number, string Label)> template = source.Build(source.Stage("combine", number, label, static (value, text) => (value + 1, text)));
        var module = new CpuPipelineModule("cpu");
        using CpuTemplateBinding<(int Number, string Label), (int Number, string Label)> binding = module.RegisterTemplate("tuple", template);
        using var fixture = new CpuFixture(module);
        using CompiledCpuPipeline<(int Number, string Label), (int Number, string Label)> instance = binding.CreateInstance();
        Assert.Equal((11, "typed"), fixture.Wait(instance.ExecuteAsync((10, "typed"))));
    }
}
