using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Logical branch ports, Any lowering and unavailable exports survive nested physical collapse.</summary>
public sealed class SingleCommandControlTests
{
    /// <summary>Imported Any joins and nested modes execute either selected typed ten-input path.</summary>
    /// <param name="mode">Backend.</param>
    /// <param name="selected">Branch decision.</param>
    /// <param name="outerMode">Containing dispatch mode.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative, false, CpuSubPipelineExecutionMode.SingleCommand)]
    [InlineData(CpuExecutionMode.ThreadPool, false, CpuSubPipelineExecutionMode.SingleCommand)]
    [InlineData(CpuExecutionMode.Cooperative, true, CpuSubPipelineExecutionMode.SingleCommand)]
    [InlineData(CpuExecutionMode.ThreadPool, true, CpuSubPipelineExecutionMode.SingleCommand)]
    [InlineData(CpuExecutionMode.Cooperative, false, CpuSubPipelineExecutionMode.PerStage)]
    [InlineData(CpuExecutionMode.ThreadPool, true, CpuSubPipelineExecutionMode.PerStage)]
    public void ImportedAnyAndMixedModes(CpuExecutionMode mode, bool selected, CpuSubPipelineExecutionMode outerMode)
    {
        using var leaf = new CpuPipelineTemplateBuilder<bool>("leaf");
        CpuBranch branch = leaf.Branch("branch", leaf.Input);
        CpuTemplateValue<int> yes = leaf.Stage("yes", leaf.Input, static _ => 3, branch.True);
        CpuTemplateValue<int> no = leaf.Stage("no", leaf.Input, static _ => 5, branch.False);
        CpuTemplateValue<int> merged = leaf.Merge("any", yes, no);
        using CpuPipelineTemplate<bool, int> template = leaf.Build(merged);
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<bool> builder = module.CreateBuilder<bool>("program");
        Func<CpuSubPipelineBuilder<bool>, CpuValue<int>> configure = child =>
        {
            CpuValue<int> value = child.Invoke("import", template, child.Input);
            Func<CpuSubPipelineBuilder<int>, CpuValue<int>> nested = inner => inner.Stage("ten", inner.Input, inner.Input, inner.Input, inner.Input, inner.Input, inner.Input, inner.Input, inner.Input, inner.Input, inner.Input, static (a, b, c, d, e, f, g, h, i, j) => a + b + c + d + e + f + g + h + i + j);
            return child.SubPipeline("nested", value, nested, CpuSubPipelineExecutionMode.SingleCommand);
        };
        CpuValue<int> output = builder.SubPipeline("outer", builder.Input, configure, outerMode);
        using CompiledCpuPipeline<bool, int> program = builder.Build(output);
        Assert.Equal(2, program.SubPipelines.Count);
        Assert.Equal(program.SubPipelines[0].Id, program.SubPipelines[1].ParentId);
        Assert.All(program.SubPipelines.SelectMany(group => group.Stages), stage => Assert.InRange(stage, 0, program.StageCount - 1));
        Assert.True(program.StageCount > program.DispatchStageCount);
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        Assert.Equal(selected ? 30 : 50, fixture.Wait(program.ExecuteAsync(selected)));
    }

    /// <summary>Skipped exports remain skipped after template import and either containing mode, never faulting an independent selected root.</summary>
    /// <param name="mode">Backend.</param>
    /// <param name="outerMode">Containing mode.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative, CpuSubPipelineExecutionMode.SingleCommand)]
    [InlineData(CpuExecutionMode.ThreadPool, CpuSubPipelineExecutionMode.SingleCommand)]
    [InlineData(CpuExecutionMode.Cooperative, CpuSubPipelineExecutionMode.PerStage)]
    [InlineData(CpuExecutionMode.ThreadPool, CpuSubPipelineExecutionMode.PerStage)]
    public void NestedSkippedExport(CpuExecutionMode mode, CpuSubPipelineExecutionMode outerMode)
    {
        using var source = new CpuPipelineTemplateBuilder<bool>("source");
        Func<CpuSubPipelineBuilder<bool>, CpuValue<int>> inner = child =>
        {
            CpuBranch branch = child.Branch("branch", child.Input);
            return child.Stage("conditional", child.Input, static _ => 3, branch.True);
        };
        CpuTemplateValue<int> selected = source.SubPipeline("inner", source.Input, inner, CpuSubPipelineExecutionMode.SingleCommand);
        using CpuPipelineTemplate<bool, int> template = source.Build(selected);
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<bool> builder = module.CreateBuilder<bool>("program");
        Func<CpuSubPipelineBuilder<bool>, CpuValue<int>> configure = child => child.Invoke("import", template, child.Input);
        CpuValue<int> output = builder.SubPipeline("outer", builder.Input, configure, outerMode);
        int consumers = 0;
        builder.Stage("consumer", output, value =>
        {
            Interlocked.Increment(ref consumers);
            return value;
        });
        using CompiledCpuPipeline<bool, bool> program = builder.Build(builder.Input);
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        Assert.False(fixture.Wait(program.ExecuteAsync(false)));
        Assert.Equal(0, consumers);
    }
}
