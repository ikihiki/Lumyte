using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Private child ownership and immutable groups survive template composition and instance creation.</summary>
public sealed class SubPipelineStructureTests
{
    /// <summary>Child callbacks run once and cannot export foreign values, capture parent handles, or mutate after closure.</summary>
    [Fact]
    public void ChildScopeIsPrivateAndClosedAfterConfigure()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("owner");
        CpuSubPipelineBuilder<int>? retained = null;
        CpuValue<int> escaped = default;
        Assert.Throws<ArgumentException>(() => builder.SubPipeline("foreign", builder.Input, child => builder.Input));
        Assert.Throws<ArgumentException>(() => builder.SubPipeline("default", builder.Input, child => default(CpuValue<int>)));
        Assert.Throws<ArgumentException>(() => builder.SubPipeline("capture", builder.Input, child => child.Stage("bad", builder.Input, static value => value)));
        CpuValue<int> result = builder.SubPipeline("valid", builder.Input, child =>
        {
            retained = child;
            escaped = child.Input;
            return child.Input;
        });
        Assert.NotNull(retained);
        Assert.Throws<InvalidOperationException>(() => retained.Stage("late", retained.Input, static value => value));
        Assert.Throws<ArgumentException>(() => builder.Stage("escape", escaped, static value => value));
        using CompiledCpuPipeline<int, int> program = builder.Build(result);
        Assert.Single(program.SubPipelines);
        using var fixture = new CpuFixture(module);
        Assert.Equal(7, fixture.Wait(program.ExecuteAsync(7)));
        Assert.Empty(typeof(CpuSubPipelineBuilder<int>).GetConstructors());
        Assert.DoesNotContain(typeof(CpuSubPipelineBuilder<int>).GetMethods(), method => method.Name is "Build" or "ExecuteAsync" or "Prepare" or "Run");
    }

    /// <summary>Configure faults and reentrant parent mutation leave the parent graph usable without leaked names or groups.</summary>
    [Fact]
    public void CallbackFailureRollsBackWithoutSealingParent()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("rollback");
        var original = new InvalidOperationException("configuration failed");
        Assert.Same(original, Assert.Throws<InvalidOperationException>(() => builder.SubPipeline<int, int>("call", builder.Input, child =>
        {
            child.SubPipeline("nested", child.Input, inner => inner.Input);
            throw original;
        })));
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("call", builder.Input, child => builder.Stage("reentrant", builder.Input, static value => value)));
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("call", builder.Input, child =>
        {
            using CompiledCpuPipeline<int, int> invalid = builder.Build(builder.Input);
            return child.Input;
        }));
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("call", builder.Input, child =>
        {
            builder.Dispose();
            return child.Input;
        }));
        CpuValue<int> output = builder.SubPipeline("call", builder.Input, child => child.Input);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        CpuSubPipelineInfo group = Assert.Single(program.SubPipelines);
        Assert.Equal(0, group.Id);
        Assert.Equal("call", group.Name);
        using var fixture = new CpuFixture(module);
        Assert.Equal(10, fixture.Wait(program.ExecuteAsync(10)));
    }

    /// <summary>Stage, edge and control budgets account for the completion boundary before importing anything.</summary>
    /// <param name="kind">The capacity being exhausted.</param>
    [Theory]
    [InlineData("stages")]
    [InlineData("edges")]
    [InlineData("controls")]
    public void CompletionBoundaryCapacityFailureIsAtomic(string kind)
    {
        PipelineBudget budget = kind switch
        {
            "stages" => new PipelineBudget { MaxStages = 4 },
            "edges" => new PipelineBudget { MaxEdges = 2 },
            _ => new PipelineBudget { MaxControls = 0 },
        };
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("bounded", budget);
        Assert.Throws<InvalidOperationException>(() => builder.SubPipeline("child", builder.Input, child =>
        {
            child.Stage("unused", child.Input, static value => value);
            return child.Stage("output", child.Input, static value => value);
        }));
        CpuValue<int> identity = builder.SubPipeline("child", builder.Input, child => child.Input);
        using CompiledCpuPipeline<int, int> program = builder.Build(identity);
        Assert.Single(program.SubPipelines);
        Assert.Equal(3, program.StageCount);
        using var fixture = new CpuFixture(module);
        Assert.Equal(11, fixture.Wait(program.ExecuteAsync(11)));
    }

    /// <summary>Nested group identities and lowering membership remain distinct through two template invocations and fresh instances.</summary>
    /// <param name="mode">The existing CPU backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void StructuralMetadataSurvivesTemplateRemapping(CpuExecutionMode mode)
    {
        using var source = new CpuPipelineTemplateBuilder<bool>("source");
        CpuTemplateValue<int> value = source.SubPipeline("outer", source.Input, child => child.SubPipeline("inner", child.Input, inner =>
        {
            CpuBranch branch = inner.Branch("choice", inner.Input);
            CpuValue<int> yes = inner.Stage("yes", inner.Input, static _ => 7, branch.True);
            CpuValue<int> no = inner.Stage("no", inner.Input, static _ => 9, branch.False);
            return inner.Merge("selected", yes, no);
        }));
        using CpuPipelineTemplate<bool, int> template = source.Build(value);
        Assert.Equal(2, template.SubPipelines.Count);
        using var outer = new CpuPipelineTemplateBuilder<bool>("twice");
        CpuTemplateValue<int> left = outer.Invoke("left", template, outer.Input);
        CpuTemplateValue<int> right = outer.Invoke("right", template, outer.Input);
        using CpuPipelineTemplate<bool, int> composed = outer.Build(outer.Stage("sum", left, right, static (a, b) => a + b));
        Assert.Equal(4, composed.SubPipelines.Count);
        Assert.True(composed.SubPipelines[0].Stages.Count > template.SubPipelines[0].Stages.Count);
        Assert.True(composed.SubPipelines[1].Stages.Count > template.SubPipelines[1].Stages.Count);
        Assert.Equal(new[] { "left/outer", "left/outer/inner", "right/outer", "right/outer/inner" }, composed.SubPipelines.Select(group => group.Name));
        Assert.Equal(new int?[] { null, 0, null, 2 }, composed.SubPipelines.Select(group => group.ParentId));
        Assert.Empty(composed.SubPipelines[0].Stages.Intersect(composed.SubPipelines[2].Stages));
        Assert.All(composed.SubPipelines, group =>
        {
            Assert.Contains(group.EntryStage, group.Stages);
            Assert.Contains(group.ExitStage, group.Stages);
            Assert.All(group.Stages, stage => Assert.InRange(stage, 0, composed.StageCount - 1));
        });
        var module = new CpuPipelineModule("cpu");
        using CpuTemplateBinding<bool, int> binding = module.RegisterTemplate("groups", composed, new CpuTemplateOptions { MaxInstances = 2 });
        template.Dispose();
        composed.Dispose();
        using var fixture = new CpuFixture(module, mode);
        using CompiledCpuPipeline<bool, int> first = binding.CreateInstance();
        using CompiledCpuPipeline<bool, int> second = binding.CreateInstance();
        Assert.Equal(4, first.SubPipelines.Count);
        Assert.Same(first.SubPipelines, second.SubPipelines);
        ValueTask<int> firstResult = first.ExecuteAsync(true);
        ValueTask<int> secondResult = second.ExecuteAsync(false);
        Assert.Equal(14, fixture.Wait(firstResult));
        Assert.Equal(18, fixture.Wait(secondResult));
        Assert.Throws<NotSupportedException>(() => ((IList<CpuSubPipelineInfo>)first.SubPipelines).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<int>)first.SubPipelines[0].Stages).Clear());
    }

    /// <summary>Generated exit-name collisions and template callback failures do not retain partial group metadata.</summary>
    [Fact]
    public void NameCollisionAndTemplateFailurePreservePreviousGraph()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("source");
        CpuTemplateValue<int> previous = source.Stage("child/exit", source.Input, static value => value + 1);
        Assert.Throws<ArgumentException>(() => source.SubPipeline("child", previous, child => child.Input));
        Assert.Throws<InvalidOperationException>(() => source.SubPipeline<int, int>("other", previous, child => throw new InvalidOperationException()));
        CpuTemplateValue<int> selected = source.SubPipeline("other", previous, child => child.Input);
        using CpuPipelineTemplate<int, int> template = source.Build(selected);
        Assert.Single(template.SubPipelines);
        var module = new CpuPipelineModule("cpu");
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("source", template);
        using var fixture = new CpuFixture(module);
        using CompiledCpuPipeline<int, int> instance = binding.CreateInstance();
        Assert.Equal(11, fixture.Wait(instance.ExecuteAsync(10)));
    }

    /// <summary>Foreign conditions cannot cross child boundaries and managed input ownership remains borrowed.</summary>
    [Fact]
    public void ForeignConditionsAreRejectedAndValuesRemainBorrowed()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<bool> other = module.CreateBuilder<bool>("conditions");
        CpuBranch foreign = other.Branch("branch", other.Input);
        using CpuPipelineBuilder<MemoryStream> builder = module.CreateBuilder<MemoryStream>("borrowed");
        Assert.Throws<ArgumentException>(() => builder.SubPipeline("invalid", builder.Input, child => child.Stage("bad", child.Input, static value => value, foreign.True)));
        other.Dispose();
        CpuValue<MemoryStream> output = builder.SubPipeline("identity", builder.Input, child => child.Input);
        using CompiledCpuPipeline<MemoryStream, MemoryStream> program = builder.Build(output);
        using var fixture = new CpuFixture(module);
        using var stream = new MemoryStream();
        Assert.Same(stream, fixture.Wait(program.ExecuteAsync(stream)));
        program.Dispose();
        Assert.True(stream.CanWrite);
        Assert.Equal(ExecutionStatus.Running, fixture.Runtime.Status);
    }

    /// <summary>Structural diagnostic paths cannot alias a nested group's existing qualified name.</summary>
    [Fact]
    public void NestedStructuralNameCollisionsAreAtomic()
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("names");
        CpuValue<int> original = builder.SubPipeline("outer", builder.Input, outer => outer.SubPipeline("inner", outer.Input, child => child.Input));
        Assert.Throws<ArgumentException>(() => builder.SubPipeline("outer/inner", builder.Input, child => child.Input));
        using CompiledCpuPipeline<int, int> program = builder.Build(original);
        Assert.Equal(2, program.SubPipelines.Count);
        using var fixture = new CpuFixture(module);
        Assert.Equal(1, fixture.Wait(program.ExecuteAsync(1)));
    }

    /// <summary>Template parent disposal is rejected before closure, and failed child configuration leaves both scopes with correct lifetimes.</summary>
    [Fact]
    public void ReentrantTemplateDisposeDoesNotCloseParent()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("template-dispose");
        CpuSubPipelineBuilder<int>? failedChild = null;
        Assert.Throws<InvalidOperationException>(() => source.SubPipeline("child", source.Input, child =>
        {
            failedChild = child;
            source.Dispose();
            return child.Input;
        }));
        Assert.NotNull(failedChild);
        Assert.Throws<InvalidOperationException>(() => failedChild.Stage("late", failedChild.Input, static value => value));
        CpuTemplateValue<int> value = source.SubPipeline("child", source.Input, child => child.Stage("add", child.Input, static input => input + 1));
        using CpuPipelineTemplate<int, int> template = source.Build(value);
        Assert.Single(template.SubPipelines);
        var module = new CpuPipelineModule("cpu");
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("template", template);
        using var fixture = new CpuFixture(module);
        using CompiledCpuPipeline<int, int> instance = binding.CreateInstance();
        Assert.Equal(11, fixture.Wait(instance.ExecuteAsync(10)));
    }
}
