using Lumyte.Execution;
using Xunit;

namespace Lumyte.Pipelines.Execution.Tests;

/// <summary>Boundary hooks observe real sources and release environment bindings on every terminal path.</summary>
public sealed class EnvironmentLifecycleTests
{
    /// <summary>Success, fault, user cancellation, inactive scope and unavailable export preserve source/parent semantics.</summary>
    /// <param name="mode">Execution backend.</param>
    /// <param name="outcome">Zero succeeds, one faults, two cancels, three is inactive, four skips export.</param>
    [Theory]
    [InlineData(CpuExecutionMode.Cooperative, 0)]
    [InlineData(CpuExecutionMode.ThreadPool, 0)]
    [InlineData(CpuExecutionMode.Cooperative, 1)]
    [InlineData(CpuExecutionMode.ThreadPool, 1)]
    [InlineData(CpuExecutionMode.Cooperative, 2)]
    [InlineData(CpuExecutionMode.ThreadPool, 2)]
    [InlineData(CpuExecutionMode.Cooperative, 3)]
    [InlineData(CpuExecutionMode.ThreadPool, 3)]
    [InlineData(CpuExecutionMode.Cooperative, 4)]
    [InlineData(CpuExecutionMode.ThreadPool, 4)]
    public void SourceObservationAndBindingCleanup(CpuExecutionMode mode, int outcome)
    {
        using var cancellation = new CancellationTokenSource();
        var original = new InvalidOperationException("operation failure");
        var module = new CpuPipelineModule("cpu");
        using CpuPipelineBuilder<int> builder = module.CreateBuilder<int>("lifecycle");
        CpuValue<bool> active = builder.Stage("active", builder.Input, _ => outcome != 3);
        CpuBranch activation = builder.Branch("activation", active);
        CompiledCpuPipeline<int, int>? running = null;
        CpuExecutionEnvironment? inside = null;
        int firstStage = -1;
        int consumed = 0;
        Func<CpuSubPipelineBuilder<int>, CpuValue<int>> configure = child =>
        {
            CpuValue<int> first = child.Stage("first", child.Input, value =>
            {
                inside = running!.LogicalNodes[firstStage].Environment;
                Assert.NotNull(inside);
                Assert.NotNull(inside.Parent);
                Assert.True(inside.WorkContext.HasValue);
                inside.WorkContext.Value.VerifyAccess();
                Assert.IsType<CpuBoundaryRunner>(CpuCommandContext.Identity);
                if (outcome == 1)
                {
                    throw original;
                }

                if (outcome == 2)
                {
                    cancellation.Cancel();
                }

                return value;
            });
            CpuValue<bool> selected = child.Stage("selected", first, _ => outcome != 4);
            CpuBranch decision = child.Branch("decision", selected);
            return child.Stage("export", first, static value => value, decision.True);
        };
        CpuValue<int> output = builder.SubPipeline("child", builder.Input, configure, CpuSubPipelineExecutionMode.SingleCommand, activation.True);
        builder.Stage("consumer", output, value =>
        {
            Assert.True(Assert.Single(running!.Boundaries.OfType<CpuBoundaryRunner>()).SourceObserved);
            Interlocked.Increment(ref consumed);
            return value;
        });
        using CompiledCpuPipeline<int, int> program = builder.Build(builder.Input);
        running = program;
        CpuSubPipelineInfo group = Assert.Single(program.SubPipelines);
        firstStage = group.Stages.First(stage => program.LogicalNodes[stage] is CpuUnaryNode<int, int>);
        CpuNode[] before = program.LogicalNodes.ToArray();
        using var fixture = new CpuFixture(module, mode, mode == CpuExecutionMode.Cooperative ? 1 : 3);
        ValueTask<int> result = program.ExecuteAsync(7, cancellation.Token);
        fixture.Until(() => result.IsCompleted);
        Assert.Throws<InvalidOperationException>(() => program.Dispose());
        if (outcome == 1)
        {
            Assert.True(result.IsFaulted);
            Assert.Same(original, Record.Exception(() => CpuFixture.Read(result)));
        }
        else if (outcome == 2)
        {
            Assert.True(result.IsCanceled);
            Assert.ThrowsAny<OperationCanceledException>(() => CpuFixture.Read(result));
        }
        else
        {
            Assert.Equal(7, CpuFixture.Read(result));
        }

        Assert.Equal(outcome == 0 ? 1 : 0, consumed);
        Assert.Equal(outcome != 3, Assert.Single(program.Boundaries.OfType<CpuBoundaryRunner>()).SourceObserved);
        Assert.Equal(outcome != 3, inside is not null);
        for (int i = 0; i < before.Length; i++)
        {
            Assert.Same(before[i], program.LogicalNodes[i]);
            Assert.Null(before[i].Environment);
        }

        program.Dispose();
    }
}
