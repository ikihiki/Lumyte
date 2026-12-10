using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Collapsing physical dispatch cannot turn a skipped logical export into success.</summary>
public sealed class SingleCommandExportTests
{
    /// <summary>An unused conditional child export skips its consumer without faulting an independent selected output.</summary>
    /// <param name="mode">Backend.</param>
    /// <param name="executionMode">Child dispatch mode.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative, CpuSubPipelineExecutionMode.SingleCommand)]
    [InlineData(CpuExecutionMode.ThreadPool, CpuSubPipelineExecutionMode.SingleCommand)]
    [InlineData(CpuExecutionMode.Cooperative, CpuSubPipelineExecutionMode.PerStage)]
    [InlineData(CpuExecutionMode.ThreadPool, CpuSubPipelineExecutionMode.PerStage)]
    public void SkippedExportDoesNotFaultIndependentOutput(CpuExecutionMode mode, CpuSubPipelineExecutionMode executionMode)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("program");
        int consumers = 0;
        CpuValue<int> exported = builder.SubPipeline(
            "child",
            builder.Input,
            child =>
        {
            CpuValue<bool> decision = child.Stage("decision", child.Input, static _ => false);
            CpuBranch branch = child.Branch("branch", decision);
            return child.Stage("conditional", child.Input, static value => value + 1, branch.True);
        },
            executionMode);
        builder.Stage("consumer", exported, value =>
        {
            Interlocked.Increment(ref consumers);
            return value;
        });
        CpuValue<int> independent = builder.Stage("independent", builder.Input, static value => value + 1);
        using CompiledCpuPipeline<int, int> program = builder.Build(independent);
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        Assert.Equal(11, fixture.Wait(program.ExecuteAsync(10)));
        Assert.Equal(0, consumers);
    }
}
