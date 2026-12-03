using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Environment binding changes dispatch policy, never the original logical operations.</summary>
public sealed class EnvironmentIdentityTests
{
    /// <summary>Factory-created references remain in logical order through boundary compilation and binding.</summary>
    [Fact]
    public void BoundaryLayoutPreservesEveryFactoryNode()
    {
        var graph = new CpuGraph(null);
        graph.Input<int>();
        graph.SubPipeline<int, int>("scope", 0, child => child.SubPipeline("nested", child.Input, inner => inner.Stage("add", inner.Input, static value => value + 1)), default, CpuSubPipelineExecutionMode.SingleCommand);
        CpuDefinition original = graph.Freeze();
        var captured = new CpuNode[original.Factories.Length];
        CpuNodeFactory[] factories = original.Factories.Select((factory, index) => new CpuNodeFactory((slots, map) => captured[index] = factory.Create(slots, map))).ToArray();
        var definition = new CpuDefinition(factories, original.Metadata, original.Gates, original.Budget, original.Groups.ToArray());
        var slots = new CpuInstanceMap(factories.Length);
        CpuNode[] nodes = definition.Create(slots);
        CpuNode[] before = nodes.ToArray();
        CpuBoundaryRunner?[] boundaries = definition.Dispatch.CreateBoundaries(nodes, slots, definition.Groups);
        using var plan = new CompiledPipelinePlan(definition.DispatchMetadata, definition.Budget);
        Assert.Equal(definition.Metadata.Stages.Length, nodes.Length);
        Assert.Equal(2, plan.StageCount);
        Assert.Single(boundaries.OfType<CpuBoundaryRunner>());
        Assert.False(typeof(CpuNode).IsAssignableFrom(typeof(CpuBoundaryRunner)));
        Assert.Null(typeof(CpuNode).Assembly.GetType("Lumyte.Pipelines.Execution.CpuSingleCommandNode"));
        for (int i = 0; i < nodes.Length; i++)
        {
            Assert.Same(captured[i], nodes[i]);
            Assert.Same(before[i], nodes[i]);
            Assert.Null(nodes[i].Environment);
        }

        foreach (CpuBoundaryRunner? boundary in boundaries)
        {
            boundary?.Clear();
        }
    }

    /// <summary>Nested modes derive immutable scope chains under one real handler and restore normal routing outside.</summary>
    /// <param name="mode">Execution backend.</param>
    /// <param name="nestedMode">Declared nested mode.</param>
    /// <param name="enclosingPerStage">Whether the command boundary inherits a normal structural scope.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative, CpuSubPipelineExecutionMode.PerStage, false)]
    [InlineData(CpuExecutionMode.Cooperative, CpuSubPipelineExecutionMode.PerStage, true)]
    [InlineData(CpuExecutionMode.ThreadPool, CpuSubPipelineExecutionMode.PerStage, false)]
    [InlineData(CpuExecutionMode.ThreadPool, CpuSubPipelineExecutionMode.PerStage, true)]
    [InlineData(CpuExecutionMode.Cooperative, CpuSubPipelineExecutionMode.SingleCommand, false)]
    [InlineData(CpuExecutionMode.Cooperative, CpuSubPipelineExecutionMode.SingleCommand, true)]
    [InlineData(CpuExecutionMode.ThreadPool, CpuSubPipelineExecutionMode.SingleCommand, false)]
    [InlineData(CpuExecutionMode.ThreadPool, CpuSubPipelineExecutionMode.SingleCommand, true)]
    public void NestedEnvironmentChainAndOriginalNodes(CpuExecutionMode mode, CpuSubPipelineExecutionMode nestedMode, bool enclosingPerStage)
    {
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("environment");
        CompiledCpuPipeline<int, int>? running = null;
        CpuExecutionEnvironment? outerEnvironment = null;
        CpuExecutionEnvironment? nestedEnvironment = null;
        object? command = null;
        int outerStage = -1;
        int nestedStage = -1;
        int consumerStage = -1;
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = outer =>
        {
            CpuValue<int> first = outer.Stage("first", outer.Input, value =>
            {
                outerEnvironment = running!.LogicalNodes[outerStage].Environment;
                Assert.NotNull(outerEnvironment);
                Assert.True(outerEnvironment.WorkContext.HasValue);
                outerEnvironment.WorkContext.Value.VerifyAccess();
                Assert.Equal(enclosingPerStage ? 1 : 0, outerEnvironment.ScopeId);
                command = Assert.IsType<CpuBoundaryRunner>(CpuCommandContext.Identity);
                return value + 1;
            });
            outerStage = first.Stage;
            Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configureInner = inner =>
            {
                CpuValue<int> last = inner.Stage("last", inner.Input, value =>
                {
                    nestedEnvironment = running!.LogicalNodes[nestedStage].Environment;
                    Assert.NotNull(nestedEnvironment);
                    Assert.Equal(enclosingPerStage ? 2 : 1, nestedEnvironment.ScopeId);
                    Assert.Same(outerEnvironment, nestedEnvironment.Parent);
                    Assert.Same(command, CpuCommandContext.Identity);
                    nestedEnvironment.WorkContext!.Value.VerifyAccess();
                    return value * 2;
                });
                nestedStage = last.Stage;
                return last;
            };
            return outer.SubPipeline("inner", first, configureInner, nestedMode);
        };
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> container = parent => parent.SubPipeline("outer", parent.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);
        CpuValue<int> output = enclosingPerStage
            ? builder.SubPipeline("normal-parent", builder.Input, container)
            : builder.SubPipeline("outer", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand);

        // Child-local IDs are remapped on import; select the unchanged typed node families in the final logical array below.
        CpuValue<int> consumer = builder.Stage("consumer", output, value =>
        {
            CpuExecutionEnvironment? outside = running!.LogicalNodes[consumerStage].Environment;
            Assert.NotNull(outside);
            Assert.Null(outside.WorkContext);
            Assert.Null(outside.Parent);
            Assert.NotSame(command, CpuCommandContext.Identity);
            Assert.IsAssignableFrom<CpuNode>(CpuCommandContext.Identity);
            Assert.True(Assert.Single(running.Boundaries.OfType<CpuBoundaryRunner>()).SourceObserved);
            CpuExecutionEnvironment? inherited = outerEnvironment!.Parent!.Parent;
            if (enclosingPerStage)
            {
                Assert.NotNull(inherited);
                Assert.Equal(0, inherited.ScopeId);
                Assert.Null(inherited.WorkContext);
                inherited = inherited.Parent;
            }

            Assert.Same(outside, inherited);
            return value;
        });
        consumerStage = consumer.Stage;
        using CompiledCpuPipeline<int, int> program = builder.Build(consumer);
        running = program;
        outerStage = program.LogicalNodes.Select((node, index) => (node, index)).First(pair => pair.node is CpuUnaryNode<int, int>).index;
        nestedStage = program.LogicalNodes.Select((node, index) => (node, index)).Where(pair => pair.node is CpuUnaryNode<int, int>).Skip(1).First().index;
        IReadOnlyList<CpuNode> logicalArray = program.LogicalNodes;
        CpuNode[] original = logicalArray.ToArray();
        Assert.Equal(program.StageCount, original.Length);
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        Assert.Equal(16, fixture.Wait(program.ExecuteAsync(7)));
        Assert.Same(logicalArray, program.LogicalNodes);
        Assert.Null(CpuCommandContext.Identity);
        Assert.Null(CpuCommandContext.WorkContext);
        Assert.NotNull(nestedEnvironment);
        Assert.Same(outerEnvironment!.Context, nestedEnvironment.Context);
        for (int i = 0; i < original.Length; i++)
        {
            Assert.Same(original[i], program.LogicalNodes[i]);
            Assert.Null(original[i].Environment);
        }
    }
}
