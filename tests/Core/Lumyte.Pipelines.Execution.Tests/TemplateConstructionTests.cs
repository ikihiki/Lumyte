using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Ownership, sealed build attempts and all-or-nothing expanded metadata.</summary>
public sealed class TemplateConstructionTests
{
    /// <summary>Template symbols never cross scopes, and a failed Build closes further valid mutation.</summary>
    [Fact]
    public void InvalidBuildSealsTemplateScope()
    {
        using var first = new CpuPipelineTemplateBuilder<int>("first");
        using var second = new CpuPipelineTemplateBuilder<int>("second");
        Assert.Throws<ArgumentException>(() => first.Stage<int, int>("invalid", default, static value => value));
        Assert.Throws<ArgumentException>(() => first.Stage("foreign", second.Input, static value => value));
        Assert.Throws<ArgumentNullException>(() => first.Stage<int, int>("null", first.Input, null!));
        Assert.Throws<ArgumentException>(() => first.Stage("Input", first.Input, static value => value));
        Assert.Throws<ArgumentException>(() => first.Merge("same", first.Input, first.Input));
        Assert.Throws<ArgumentException>(() => first.Build(second.Input));
        Assert.Throws<InvalidOperationException>(() => first.Stage("late", first.Input, static value => value));
        Assert.Throws<InvalidOperationException>(() => first.Build(first.Input));
        first.Dispose();
        first.Dispose();
    }

    /// <summary>Foreign conditions and closed definitions do not consume append names or corrupt previous symbols.</summary>
    [Fact]
    public void InvalidInvokeLeavesGraphUsable()
    {
        using var identitySource = new CpuPipelineTemplateBuilder<bool>("identity");
        using CpuPipelineTemplate<bool, bool> identity = identitySource.Build(identitySource.Input);
        using var foreign = new CpuPipelineTemplateBuilder<bool>("foreign");
        CpuBranch other = foreign.Branch("branch", foreign.Input);
        using var source = new CpuPipelineTemplateBuilder<bool>("outer");
        Assert.Throws<ArgumentException>(() => source.Invoke("call", identity, source.Input, other.True));
        CpuTemplateValue<bool> result = source.Invoke("call", identity, source.Input);
        Assert.Throws<ArgumentException>(() => source.Invoke("call", identity, source.Input));
        identity.Dispose();
        Assert.Throws<ObjectDisposedException>(() => source.Invoke("closed", identity, source.Input));
        using CpuPipelineTemplate<bool, bool> template = source.Build(result);
        var module = new CpuPipelineModule("cpu");
        using CpuTemplateBinding<bool, bool> binding = module.RegisterTemplate("identity", template);
        using var fixture = new CpuFixture(module);
        using CompiledCpuPipeline<bool, bool> instance = binding.CreateInstance();
        Assert.False(fixture.Wait(instance.ExecuteAsync(false)));
    }

    /// <summary>Expanded stage, edge and control limits reject calls without reserving their names.</summary>
    /// <param name="kind">The capacity being exercised.</param>
    [Theory]
    [InlineData("stages")]
    [InlineData("edges")]
    [InlineData("controls")]
    public void CapacityFailureRollsBackBothConstructionPaths(string kind)
    {
        using var source = new CpuPipelineTemplateBuilder<int>("large");
        CpuTemplateValue<int> a = source.Stage("a", source.Input, static value => value + 1);
        CpuTemplateValue<int> b = source.Stage("b", source.Input, static value => value + 2);
        using CpuPipelineTemplate<int, int> large = source.Build(source.Stage("join", a, b, static (left, right) => left + right));
        using var smallSource = new CpuPipelineTemplateBuilder<int>("identity");
        using CpuPipelineTemplate<int, int> small = smallSource.Build(smallSource.Input);
        PipelineBudget budget = kind switch
        {
            "stages" => new PipelineBudget { MaxStages = 3 },
            "edges" => new PipelineBudget { MaxEdges = 2 },
            _ => new PipelineBudget { MaxControls = 0 },
        };
        using var outer = new CpuPipelineTemplateBuilder<int>("outer", budget);
        Assert.Throws<InvalidOperationException>(() => outer.Invoke("call", large, outer.Input));
        CpuTemplateValue<int> selected = outer.Invoke("call", small, outer.Input);
        using CpuPipelineTemplate<int, int> composed = outer.Build(selected);
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("regular", budget);
        Assert.Throws<InvalidOperationException>(() => builder.Invoke("call", large, builder.Input));
        using CompiledCpuPipeline<int, int> regular = builder.Build(builder.Invoke("call", small, builder.Input));
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("composed", composed);
        using var fixture = new CpuFixture(module);
        Assert.Equal(10, fixture.Wait(regular.ExecuteAsync(10)));
        using CompiledCpuPipeline<int, int> instance = binding.CreateInstance();
        Assert.Equal(20, fixture.Wait(instance.ExecuteAsync(20)));
    }

    /// <summary>Conditioned identity outputs remain unavailable when the relay is skipped.</summary>
    [Fact]
    public void InactiveIdentityIsNotDefaultSuccess()
    {
        using var source = new CpuPipelineTemplateBuilder<bool>("identity");
        using CpuPipelineTemplate<bool, bool> template = source.Build(source.Input);
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<bool> builder = module.CreateBuilder<bool>("call");
        CpuBranch branch = builder.Branch("choice", builder.Input);
        using CompiledCpuPipeline<bool, bool> program = builder.Build(builder.Invoke("identity", template, builder.Input, branch.True));
        using var fixture = new CpuFixture(module);
        ValueTask<bool> result = program.ExecuteAsync(false);
        fixture.Until(() => result.IsCompleted);
        Assert.False(result.IsCanceled);
        Assert.Throws<InvalidOperationException>(() => CpuFixture.Read(result));
    }

    /// <summary>Templates built independently remain mutable until their own Build, despite another module freeze.</summary>
    [Fact]
    public void TemplateConstructionIsRuntimeIndependent()
    {
        using var source = new CpuPipelineTemplateBuilder<int>("independent");
        var module = new CpuPipelineModule("cpu");
        using var fixture = new CpuFixture(module);
        using CpuPipelineTemplate<int, string> template = source.Build(source.Stage("text", source.Input, static value => "n=" + value));
        Assert.Equal(2, template.StageCount);
        Assert.Throws<InvalidOperationException>(() => module.RegisterTemplate("late", template));
        Assert.Throws<InvalidOperationException>(() => source.Build(source.Input));
    }
}
