using System.Collections.Concurrent;
using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>CPU declaration ownership, finite capacities and module freeze boundaries.</summary>
public sealed class ConstructionTests
{
    /// <summary>Default and foreign value and condition handles cannot cross construction scopes.</summary>
    [Fact]
    public void ValuesAndConditionsAreOwnerChecked()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<bool> first = module.CreateBuilder<bool>("first");
        using CpuPipelineBuilder<bool> second = module.CreateBuilder<bool>("second");
        Assert.Throws<ArgumentException>(() => first.Stage<bool, bool>("default", default, value => value));
        Assert.Throws<ArgumentException>(() => first.Stage("foreign", second.Input, value => value));
        Assert.Throws<ArgumentException>(() => first.Build(second.Input));
        CpuBranch foreign = second.Branch("decision", second.Input);
        Assert.Throws<ArgumentException>(() => first.Stage("foreign-condition", first.Input, value => value, foreign.True));
        Assert.Throws<ArgumentException>(() => first.Merge("same", first.Input, first.Input));
        CpuBranch invalid = default;
        Assert.Throws<InvalidOperationException>(() => invalid.True);
        Assert.Throws<InvalidOperationException>(() => invalid.False);
    }

    /// <summary>Build happens once, unique names are enforced, and abandoned construction scopes close deterministically.</summary>
    [Fact]
    public void ConstructionLifecycleIsDeterministic()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("one");
        Assert.Throws<ArgumentException>(() => module.CreateBuilder<int>("one"));
        builder.Stage("work", builder.Input, value => value);
        Assert.Throws<ArgumentException>(() => builder.Stage("work", builder.Input, value => value));
        Assert.Throws<ArgumentException>(() => builder.Stage("Input", builder.Input, value => value));
        using CompiledCpuPipeline<int, int> program = builder.Build(builder.Input);
        Assert.Throws<InvalidOperationException>(() => builder.Build(builder.Input));
        Assert.Throws<InvalidOperationException>(() => builder.Stage("late", builder.Input, value => value));
        using CpuPipelineBuilder<int> abandoned = module.CreateBuilder<int>("abandoned");
        abandoned.Dispose();
        abandoned.Dispose();
        Assert.Throws<InvalidOperationException>(() => abandoned.Build(abandoned.Input));
        using var fixture = new CpuFixture(module);
        Assert.Throws<InvalidOperationException>(() => module.CreateBuilder<int>("late"));
        Assert.Equal(3, fixture.Wait(program.ExecuteAsync(3)));
    }

    /// <summary>Declare rejects forgotten unbuilt scopes instead of silently omitting work, and freezes immediately.</summary>
    [Fact]
    public void UnbuiltScopeRejectsModuleDeclaration()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("forgotten");
        Assert.Throws<InvalidOperationException>(() => new ExecutionRuntime([module]));
        Assert.Throws<InvalidOperationException>(() => builder.Build(builder.Input));
        Assert.Throws<InvalidOperationException>(() => builder.Stage("late", builder.Input, value => value));
        Assert.Throws<InvalidOperationException>(() => module.CreateBuilder<int>("late"));
    }

    /// <summary>Input and controls count toward graph limits; repeated binary inputs deduplicate only their dependency.</summary>
    [Fact]
    public void LogicalBudgetIsCheckedBeforeGrowth()
    {
        var module = new CpuPipelineModule("cpu");
        Assert.Throws<ArgumentOutOfRangeException>(() => module.CreateBuilder<int>("negative", new PipelineBudget { MaxEdges = -1 }));
        Assert.Throws<InvalidOperationException>(() => module.CreateBuilder<int>("zero", new PipelineBudget { MaxStages = 0 }));
        using CpuPipelineBuilder<int> bounded = module.CreateBuilder<int>("bounded", new PipelineBudget { MaxStages = 1 });
        Assert.Throws<InvalidOperationException>(() => bounded.Stage("too-many", bounded.Input, value => value));
        using CpuPipelineBuilder<int> noEdges = module.CreateBuilder<int>("no-edges", new PipelineBudget { MaxEdges = 0 });
        Assert.Throws<InvalidOperationException>(() => noEdges.Stage("edge", noEdges.Input, value => value));
        using CpuPipelineBuilder<int> noControls = module.CreateBuilder<int>("no-controls", new PipelineBudget { MaxControls = 0 });
        CpuValue<int> same = noControls.Stage("same", noControls.Input, noControls.Input, (left, right) => left + right);
        Assert.Throws<InvalidOperationException>(() => noControls.Stage("join", noControls.Input, same, (left, right) => left + right));
        using CompiledCpuPipeline<int, int> program = noControls.Build(same);
        bounded.Dispose();
        noEdges.Dispose();
        using var fixture = new CpuFixture(module);
        Assert.Equal(8, fixture.Wait(program.ExecuteAsync(4)));
    }

    /// <summary>Only one concurrent caller can submit the root, even when admission races across threads.</summary>
    [Fact]
    public void ConcurrentExecutionHasOneWinner()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("concurrent");
        using CompiledCpuPipeline<int, int> program = builder.Build(builder.Input);
        using var fixture = new CpuFixture(module);
        var accepted = new ConcurrentBag<ValueTask<int>>();
        int rejected = 0;
        Parallel.For(0, 16, value =>
        {
            try
            {
                accepted.Add(program.ExecuteAsync(value));
            }
            catch (InvalidOperationException)
            {
                Interlocked.Increment(ref rejected);
            }
        });
        Assert.Single(accepted);
        Assert.Equal(15, rejected);
        fixture.Wait(accepted.Single());
    }

    /// <summary>Public construction cannot import arbitrary owner ports or configure dispatch targets.</summary>
    [Fact]
    public void PublicConstructionDoesNotAcceptRawExecutionPorts()
    {
        Type builder = typeof(CpuPipelineBuilder<int>);
        Assert.Empty(builder.GetConstructors());
        Assert.DoesNotContain(builder.GetMethods().SelectMany(method => method.GetParameters()), parameter => parameter.ParameterType.Name.StartsWith("CommandPort", StringComparison.Ordinal) || parameter.ParameterType.Name.StartsWith("WorkKey", StringComparison.Ordinal) || parameter.ParameterType == typeof(WorkOptions));
        Assert.DoesNotContain(typeof(CompiledCpuPipeline<int, int>).GetMethods(), method => method.ReturnType == typeof(CompiledPipelinePlan) || method.Name is "Prepare" or "Reset" or "Run");
    }
}
