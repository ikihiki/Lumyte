using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Typed compositions run through actual cooperative and worker Execution backends.</summary>
public sealed class CompositionTests
{
    /// <summary>Unary, heterogeneous binary and repeated inputs preserve argument order and producer sharing.</summary>
    /// <param name="mode">The existing CPU backend.</param>
    /// <param name="concurrency">The existing worker limit.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative, 1)]
    [InlineData(CpuExecutionMode.ThreadPool, 1)]
    [InlineData(CpuExecutionMode.ThreadPool, 3)]
    public void TypedDiamondAndRepeatedInput(CpuExecutionMode mode, int concurrency)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("diamond");
        int producerCalls = 0;
        CpuValue<int> source = builder.Stage("producer", builder.Input, value =>
        {
            Interlocked.Increment(ref producerCalls);
            return value + 1;
        });
        CpuValue<string> label = builder.Stage("label", source, value => "n=" + value);
        CpuValue<int> twice = builder.Stage("twice", source, source, (left, right) => left + right);
        CpuValue<string> output = builder.Stage("join", label, twice, (text, number) => text + ":" + number);
        using CompiledCpuPipeline<int, string> program = builder.Build(output);
        builder.Dispose();
        Assert.Equal(0, producerCalls);
        using var fixture = new CpuFixture(module, mode, concurrency);
        Assert.Equal(0, producerCalls);
        Assert.Equal("n=11:22", fixture.Wait(program.ExecuteAsync(10)));
        Assert.Equal(1, producerCalls);
        Assert.Throws<InvalidOperationException>(() => program.ExecuteAsync(20));
    }

    /// <summary>Independent asynchronous stages release one another without holding the only worker.</summary>
    /// <param name="mode">The existing CPU backend.</param>
    /// <param name="concurrency">The existing worker limit.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative, 1)]
    [InlineData(CpuExecutionMode.ThreadPool, 1)]
    [InlineData(CpuExecutionMode.ThreadPool, 3)]
    public void AsyncBranchesCrossReleaseAndBinaryAwait(CpuExecutionMode mode, int concurrency)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("async");
        var leftEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var rightEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CpuValue<int> left = builder.StageAsync<int, int>("left", builder.Input, async (value, _) =>
        {
            leftEntered.SetResult();
            await rightEntered.Task;
            return value + 1;
        });
        CpuValue<string> right = builder.StageAsync<int, string>("right", builder.Input, async (value, _) =>
        {
            rightEntered.SetResult();
            await leftEntered.Task;
            return "value=" + value;
        });
        CpuValue<string> output = builder.StageAsync<int, string, string>("join", left, right, async (number, text, _) =>
        {
            await Task.Yield();
            return text + ":" + number;
        });
        using CompiledCpuPipeline<int, string> program = builder.Build(output);
        using var fixture = new CpuFixture(module, mode, concurrency);
        Assert.Equal("value=10:11", fixture.Wait(program.ExecuteAsync(10)));
    }

    /// <summary>Selective merge waits for both ports and reads only the selected typed value.</summary>
    /// <param name="selected">The selected boolean port.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BranchSelectsExactlyOneCandidate(bool selected)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<bool> builder = module.CreateBuilder<bool>("branch");
        CpuBranch branch = builder.Branch("decision", builder.Input);
        int yesCalls = 0;
        int noCalls = 0;
        CpuValue<string> yes = builder.Stage(
            "yes",
            builder.Input,
            _ =>
            {
                yesCalls++;
                return "yes";
            },
            branch.True);
        CpuValue<string> no = builder.Stage(
            "no",
            builder.Input,
            _ =>
            {
                noCalls++;
                return "no";
            },
            branch.False);
        using CompiledCpuPipeline<bool, string> program = builder.Build(builder.Merge("merge", yes, no));
        using var fixture = new CpuFixture(module);
        Assert.Equal(selected ? "yes" : "no", fixture.Wait(program.ExecuteAsync(selected)));
        Assert.Equal(selected ? 1 : 0, yesCalls);
        Assert.Equal(selected ? 0 : 1, noCalls);
    }

    /// <summary>Merge faults on two available values, and selected skipped output never returns default.</summary>
    /// <param name="bothAvailable">Whether merge sees both values or the selected output is skipped.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InvalidSelectedOutputFaults(bool bothAvailable)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<bool> builder = module.CreateBuilder<bool>("invalid-output");
        CpuValue<int> output;
        if (bothAvailable)
        {
            CpuValue<int> left = builder.Stage("left", builder.Input, _ => 10);
            CpuValue<int> right = builder.Stage("right", builder.Input, _ => 20);
            output = builder.Merge("merge", left, right);
        }
        else
        {
            CpuBranch branch = builder.Branch("decision", builder.Input);
            output = builder.Stage("only-true", builder.Input, _ => 10, branch.True);
        }

        using CompiledCpuPipeline<bool, int> program = builder.Build(output);
        using var fixture = new CpuFixture(module);
        ValueTask<int> result = program.ExecuteAsync(false);
        fixture.Until(() => result.IsCompleted);
        Assert.Throws<InvalidOperationException>(() => CpuFixture.Read(result));
    }

    /// <summary>Multiple programs share one module without sharing values, and identity still includes declared side effects.</summary>
    [Fact]
    public void MultipleProgramsAndIdentityKeepAllDeclaredNodes()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> first = module.CreateBuilder<int>("first/slash");
        int sideEffects = 0;
        first.Stage("extra", first.Input, value =>
        {
            sideEffects++;
            return value * 2;
        });
        using CompiledCpuPipeline<int, int> identity = first.Build(first.Input);
        using CpuPipelineBuilder<int> second = module.CreateBuilder<int>("second");
        using CompiledCpuPipeline<int, string> text = second.Build(second.Stage("to-text", second.Input, value => value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        using var fixture = new CpuFixture(module);
        Assert.Equal(10, fixture.Wait(identity.ExecuteAsync(10)));
        Assert.Equal("20", fixture.Wait(text.ExecuteAsync(20)));
        Assert.Equal(1, sideEffects);
        Assert.Equal(2, identity.StageCount);
    }

    /// <summary>Cooperative execution never invokes user work until the caller pumps.</summary>
    [Fact]
    public void CallerControlsCooperativePumping()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("pump");
        int called = 0;
        using CompiledCpuPipeline<int, int> program = builder.Build(builder.Stage("work", builder.Input, value =>
        {
            called++;
            return value;
        }));
        using var fixture = new CpuFixture(module);
        ValueTask<int> result = program.ExecuteAsync(7);
        Assert.Equal(0, called);
        Assert.False(result.IsCompleted);
        fixture.Runtime.PumpJobs(1, TimeSpan.FromSeconds(1));
        Assert.Equal(0, called);
        Assert.Equal(7, fixture.Wait(result));
        Assert.Equal(1, called);
    }

    /// <summary>A long chain yields each routed step to the existing workflow queue instead of recursive user dispatch.</summary>
    [Fact]
    public void LongChainUsesExistingPumpedQueue()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("chain");
        CpuValue<int> value = builder.Input;
        for (int i = 0; i < 512; i++)
        {
            value = builder.Stage("n" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), value, number => number + 1);
        }

        using CompiledCpuPipeline<int, int> program = builder.Build(value);
        using var fixture = new CpuFixture(module);
        Assert.Equal(522, fixture.Wait(program.ExecuteAsync(10)));
    }
}
