using System.Collections.Concurrent;
using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>SingleCommand uses one real CPU handler, not merely a shared runtime or worker thread.</summary>
public sealed class SingleCommandExecutionTests
{
    /// <summary>All child operations share one real command lease and its actual WorkContext; PerStage retains distinct node commands.</summary>
    /// <param name="mode">Backend.</param>
    /// <param name="executionMode">Dispatch mode.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative, CpuSubPipelineExecutionMode.SingleCommand)]
    [InlineData(CpuExecutionMode.ThreadPool, CpuSubPipelineExecutionMode.SingleCommand)]
    [InlineData(CpuExecutionMode.Cooperative, CpuSubPipelineExecutionMode.PerStage)]
    [InlineData(CpuExecutionMode.ThreadPool, CpuSubPipelineExecutionMode.PerStage)]
    public void ActualCommandAndContextIdentity(CpuExecutionMode mode, CpuSubPipelineExecutionMode executionMode)
    {
        var commands = new ConcurrentBag<object>();
        var threads = new ConcurrentBag<int>();
        int operations = 0;
        SynchronizationContext? ambient = SynchronizationContext.Current;
        int Observe(int value)
        {
            object? command = CpuCommandContext.Identity;
            Assert.NotNull(command);
            if (executionMode == CpuSubPipelineExecutionMode.SingleCommand)
            {
                Assert.IsType<CpuBoundaryRunner>(command);
            }
            else
            {
                Assert.IsAssignableFrom<CpuNode>(command);
            }

            Assert.True(CpuCommandContext.WorkContext.HasValue);
            CpuCommandContext.WorkContext.Value.VerifyAccess();
            if (mode == CpuExecutionMode.Cooperative)
            {
                Assert.Same(ambient, SynchronizationContext.Current);
            }
            else
            {
                Assert.Null(SynchronizationContext.Current);
            }

            commands.Add(command);
            threads.Add(Environment.CurrentManagedThreadId);
            Interlocked.Increment(ref operations);
            return value;
        }

        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("identity");
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<int> first = child.Stage("first", child.Input, Observe);
            child.Stage("unused", child.Input, Observe);
            CpuValue<int> sum = child.Stage("ten", first, first, first, first, first, first, first, first, first, first, (a, b, c, d, e, f, g, h, i, j) => Observe(a + b + c + d + e + f + g + h + i + j));
            return child.SubPipeline("nested", sum, nested => nested.Stage("last", nested.Input, Observe));
        };
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, configure, executionMode);
        Assert.Equal(0, operations);
        using CompiledCpuPipeline<int, int> program = builder.Build(output);
        Assert.Equal(0, operations);
        Assert.Equal(2, program.SubPipelines.Count);
        Assert.Equal(executionMode, program.SubPipelines[0].ExecutionMode);
        Assert.Equal(CpuSubPipelineExecutionMode.PerStage, program.SubPipelines[1].ExecutionMode);
        Assert.All(program.SubPipelines[1].Stages, member => Assert.Contains(member, program.SubPipelines[0].Stages));
        Assert.Equal(executionMode == CpuSubPipelineExecutionMode.SingleCommand ? 2 : program.StageCount, program.DispatchStageCount);
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        Assert.Equal(70, fixture.Wait(program.ExecuteAsync(7)));
        Assert.Equal(4, operations);
        Assert.Equal(executionMode == CpuSubPipelineExecutionMode.SingleCommand ? 1 : 4, commands.Distinct().Count());
        if (executionMode == CpuSubPipelineExecutionMode.SingleCommand)
        {
            Assert.Single(threads.Distinct());
        }
    }

    /// <summary>Nested collapse preserves logical IDs, captures and independent instance slots while sharing only endpoints.</summary>
    /// <param name="mode">Backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void NestedTemplateTwoInstances(CpuExecutionMode mode)
    {
        using var leaf = new CpuPipelineTemplateBuilder<int>("leaf");
        CpuTemplateValue<int> incremented = leaf.Stage("add", leaf.Input, static value => value + 1);
        using CpuPipelineTemplate<int, int> leafTemplate = leaf.Build(incremented);
        using var source = new CpuPipelineTemplateBuilder<int>("source");
        var commands = new ConcurrentBag<object>();
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<int> first = child.Invoke("import", leafTemplate, child.Input);
            Func<CpuSubPipelineBuilder<int>, CpuValue<int>> nested = inner => inner.Stage("multiply", inner.Input, value =>
            {
                commands.Add(CpuCommandContext.Identity!);
                return value * 2;
            });
            return child.SubPipeline("nested", first, nested, CpuSubPipelineExecutionMode.SingleCommand);
        };
        CpuTemplateValue<int> output = source.SubPipeline("outer", source.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);
        using CpuPipelineTemplate<int, int> template = source.Build(output);
        Assert.Equal(2, template.DispatchStageCount);
        Assert.True(template.StageCount > template.DispatchStageCount);
        var module = new CpuPipelineModule("cpu");
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("binding", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        using CompiledCpuPipeline<int, int> firstInstance = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> secondInstance = binding.CreateInstance();
        Assert.Equal(template.StageCount, firstInstance.StageCount);
        Assert.Equal(template.DispatchStageCount, firstInstance.DispatchStageCount);
        Assert.Equal(2, firstInstance.SubPipelines.Count);
        Assert.Equal(firstInstance.SubPipelines[0].Id, firstInstance.SubPipelines[1].ParentId);
        Assert.Equal(8, fixture.Wait(firstInstance.ExecuteAsync(3)));
        Assert.Equal(20, fixture.Wait(secondInstance.ExecuteAsync(9)));
        Assert.Equal(2, commands.Distinct().Count());
    }

    /// <summary>Identity export still executes unused child work before releasing the outside consumer; inactive groups execute nothing.</summary>
    /// <param name="mode">Backend.</param>
    /// <param name="active">Activation branch.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative, false)]
    [InlineData(CpuExecutionMode.ThreadPool, false)]
    [InlineData(CpuExecutionMode.Cooperative, true)]
    [InlineData(CpuExecutionMode.ThreadPool, true)]
    public void IdentityAndActivation(CpuExecutionMode mode, bool active)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<bool> builder = module.CreateBuilder<bool>("identity");
        CpuBranch branch = builder.Branch("branch", builder.Input);
        int operations = 0;
        Func<CpuSubPipelineBuilder<bool>, CpuValue<bool>> configure = child =>
        {
            child.Stage("unused", child.Input, value =>
            {
                Interlocked.Increment(ref operations);
                return value;
            });
            return child.Input;
        };
        CpuValue<bool> output = builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand, branch.True);
        builder.Stage("after", output, value =>
        {
            Assert.Equal(1, Volatile.Read(ref operations));
            Interlocked.Increment(ref operations);
            return value;
        });
        using CompiledCpuPipeline<bool, bool> program = builder.Build(builder.Input);
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        Assert.Equal(active, fixture.Wait(program.ExecuteAsync(active)));
        Assert.Equal(active ? 2 : 0, operations);
    }
}
