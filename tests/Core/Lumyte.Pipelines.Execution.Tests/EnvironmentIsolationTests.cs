using System.Collections.Concurrent;
using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Scoped command policy never leaks to siblings or fresh concurrent template instances.</summary>
public sealed class EnvironmentIsolationTests
{
    /// <summary>Two sibling regions and an ordinary node retain distinct policy while two roots overlap.</summary>
    /// <param name="mode">Execution backend.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative)]
    [InlineData(CpuExecutionMode.ThreadPool)]
    public void ParallelSiblingsAndTwoInstances(CpuExecutionMode mode)
    {
        using var entered = new CountdownEvent(2);
        using var release = new ManualResetEventSlim();
        var instances = new Dictionary<int, CompiledCpuPipeline<int, int>>();
        var observations = new ConcurrentBag<(int Input, int Scope, CpuExecutionEnvironment Environment, object Command)>();
        int[] stageIds = new int[3];
        int Observe(int value, int scope)
        {
            CpuNode node = instances[value].LogicalNodes[stageIds[scope]];
            CpuExecutionEnvironment? environment = node.Environment;
            Assert.NotNull(environment);
            object? identity = CpuCommandContext.Identity;
            Assert.NotNull(identity);
            if (scope < 2)
            {
                Assert.IsType<CpuBoundaryRunner>(identity);
                Assert.True(environment.WorkContext.HasValue);
                environment.WorkContext.Value.VerifyAccess();
                Assert.Equal(scope, environment.ScopeId);
            }
            else
            {
                Assert.Same(node, identity);
                Assert.Null(environment.WorkContext);
                Assert.Null(environment.ScopeId);
                Assert.Null(environment.Parent);
            }

            observations.Add((value, scope, environment, identity));
            if (scope == 0 && mode == CpuExecutionMode.ThreadPool)
            {
                entered.Signal();
                if (!release.Wait(TimeSpan.FromSeconds(5)))
                {
                    throw new TimeoutException("The test did not release the two actual command handlers.");
                }
            }

            return value;
        }

        using var source = new CpuPipelineTemplateBuilder<int>("template");
        CpuTemplateValue<int> left = source.SubPipeline("left", source.Input, child => child.Stage("observe", child.Input, value => Observe(value, 0)), CpuSubPipelineExecutionMode.SingleCommand);
        CpuTemplateValue<int> right = source.SubPipeline("right", source.Input, child => child.Stage("observe", child.Input, value => Observe(value, 1)), CpuSubPipelineExecutionMode.SingleCommand);
        source.Stage("ordinary", source.Input, value => Observe(value, 2));
        CpuTemplateValue<int> sum = source.Stage("sum", left, right, static (a, b) => a + b);
        using CpuPipelineTemplate<int, int> template = source.Build(sum);
        var module = new CpuPipelineModule("cpu");
        using CpuTemplateBinding<int, int> binding = module.RegisterTemplate("binding", template, new CpuTemplateOptions { MaxInstances = 2 });
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        using CompiledCpuPipeline<int, int> first = binding.CreateInstance();
        using CompiledCpuPipeline<int, int> second = binding.CreateInstance();
        instances.Add(3, first);
        instances.Add(9, second);
        stageIds = first.LogicalNodes.Select((node, index) => (node, index)).Where(pair => pair.node is CpuUnaryNode<int, int>).Select(pair => pair.index).ToArray();
        CpuNode[] firstNodes = first.LogicalNodes.ToArray();
        CpuNode[] secondNodes = second.LogicalNodes.ToArray();
        Assert.Equal(first.StageCount, firstNodes.Length);
        Assert.Equal(second.StageCount, secondNodes.Length);
        ValueTask<int> firstResult = first.ExecuteAsync(3);
        ValueTask<int> secondResult = second.ExecuteAsync(9);
        try
        {
            if (mode == CpuExecutionMode.ThreadPool)
            {
                fixture.Until(() => entered.IsSet);
                Assert.False(firstResult.IsCompleted);
                Assert.False(secondResult.IsCompleted);
            }
        }
        finally
        {
            release.Set();
        }

        Assert.Equal(6, fixture.Wait(firstResult));
        Assert.Equal(18, fixture.Wait(secondResult));
        Assert.Equal(6, observations.Count);
        Assert.Equal(4, observations.Where(item => item.Scope < 2).Select(item => item.Command).Distinct().Count());
        foreach (int input in new[] { 3, 9 })
        {
            (int Input, int Scope, CpuExecutionEnvironment Environment, object Command) leftObservation = Assert.Single(observations, item => item.Input == input && item.Scope == 0);
            (int Input, int Scope, CpuExecutionEnvironment Environment, object Command) rightObservation = Assert.Single(observations, item => item.Input == input && item.Scope == 1);
            (int Input, int Scope, CpuExecutionEnvironment Environment, object Command) ordinary = Assert.Single(observations, item => item.Input == input && item.Scope == 2);
            Assert.NotSame(leftObservation.Environment, rightObservation.Environment);
            Assert.NotSame(leftObservation.Environment.Parent, rightObservation.Environment.Parent);
            Assert.Same(ordinary.Environment, leftObservation.Environment.Parent!.Parent);
            Assert.Same(ordinary.Environment, rightObservation.Environment.Parent!.Parent);
            Assert.Same(ordinary.Environment.Context, leftObservation.Environment.Context);
            Assert.Same(ordinary.Environment.Context, rightObservation.Environment.Context);
        }

        CpuExecutionContext firstContext = observations.First(item => item.Input == 3).Environment.Context;
        Assert.All(observations.Where(item => item.Input == 9), item => Assert.NotSame(firstContext, item.Environment.Context));
        for (int i = 0; i < firstNodes.Length; i++)
        {
            Assert.Same(firstNodes[i], first.LogicalNodes[i]);
            Assert.Same(secondNodes[i], second.LogicalNodes[i]);
            Assert.NotSame(firstNodes[i], secondNodes[i]);
            Assert.Null(firstNodes[i].Environment);
            Assert.Null(secondNodes[i].Environment);
        }

        Assert.All(first.Boundaries.OfType<CpuBoundaryRunner>(), boundary => Assert.True(boundary.SourceObserved));
        Assert.All(second.Boundaries.OfType<CpuBoundaryRunner>(), boundary => Assert.True(boundary.SourceObserved));
    }
}
