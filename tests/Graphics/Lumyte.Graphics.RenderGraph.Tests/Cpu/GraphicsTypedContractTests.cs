using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Exercises contract-only root acquisition and typed stages through the real compiler.</summary>
public sealed partial class GraphicsTypedContractTests
{
    /// <summary>Checks once-per-invocation acquisition and isolated asynchronous preparation.</summary>
    /// <returns>The asynchronous test operation.</returns>
    [Fact]
    public async Task TypedInvocationsPrepareFreshValuesBeforeRecordingAsync()
    {
        var events = new List<string>();
        var field = new GraphicsInputField<int, int>("number", value =>
        {
            events.Add($"input:{value}");
            return value;
        });
        var shape = new GraphicsShape<int>([]);
        var root = new GraphicsStageContract<int, int>(new([field]), shape, [], [], GraphicsStageEffects.None, inputProjection: projection => projection.Value(field));
        var contract = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.None);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<int> input = author.Input(new GraphicsInputStage<int, int>(root));
        GraphicsValue<int> prepared = author.StageAsync("prepare", input, new GraphicsAsyncCpuStage<int, int>(contract, async (_, value, token) =>
        {
            await Task.Yield();
            token.ThrowIfCancellationRequested();
            events.Add($"prepare:{value}");
            return checked(value * 2);
        }));
        GraphicsValue<int> output = author.Stage("record", prepared, new GraphicsRecordingStage<int, int>(contract, (_, value) =>
        {
            events.Add($"record:{value}");
            return value;
        }));
        using GraphicsPipelineTemplate<int, int> template = author.Compile<int, int>(output);
        using var builder = new GraphicsPipelineBuilder();
        builder.Invoke(template, 3);
        builder.Invoke(template, 7);
        Assert.Equal(["input:3", "input:7"], events);
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        await plan.RecordAsync(commands);
        Assert.Equal(["input:3", "input:7", "prepare:3", "prepare:7", "record:6", "record:14"], events);
        commands.Dispose();
    }

    /// <summary>Checks output selection does not root pure CPU work, while declared effects remain live.</summary>
    /// <returns>The asynchronous test operation.</returns>
    [Fact]
    public async Task NoneCullsPureWorkButKeepsObservableEffectsAsync()
    {
        var shape = new GraphicsShape<int>([]);
        var root = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.None, inputProjection: _ => 0);
        var pure = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.None);
        var effects = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.Observable);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<int> input = author.Input(new GraphicsInputStage<int, int>(root));
        author.Stage("dead", input, new GraphicsCpuStage<int, int>(pure, (_, _) => throw new InvalidOperationException("culled")));
        int calls = 0;
        GraphicsValue<int> output = author.Stage("effect", input, new GraphicsCpuStage<int, int>(effects, (_, value) =>
        {
            calls++;
            return value;
        }));
        using GraphicsPipelineTemplate<int, int> template = author.Compile<int, int>(output);
        using var builder = new GraphicsPipelineBuilder();
        builder.Invoke(template, 0, GraphicsOutputSelection.None);
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        await plan.RecordAsync(commands);
        Assert.Equal(1, calls);
        Assert.Equal(1, plan.Statistics.CulledPasses);
        commands.Dispose();
    }

    /// <summary>Checks a failing root preflight leaves the destination usable.</summary>
    [Fact]
    public void RootFailureDoesNotMutateDestination()
    {
        var shape = new GraphicsShape<int>([]);
        var root = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.None, inputProjection: _ => 0, validateInput: value => ArgumentOutOfRangeException.ThrowIfNegative(value));
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<int> input = author.Input(new GraphicsInputStage<int, int>(root));
        using GraphicsPipelineTemplate<int, int> template = author.Compile<int, int>(input);
        using var builder = new GraphicsPipelineBuilder();
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.Invoke(template, -1));
        Assert.True(builder.IsBuilding);
        builder.Invoke(template, 0);
        using CompiledGraphicsPipeline plan = builder.Compile();
    }

    /// <summary>Checks a faulted cancellation exception remains the original failure through typed preparation.</summary>
    /// <returns>The asynchronous test operation.</returns>
    [Fact]
    public async Task FaultedCancellationExceptionRemainsFaultedAsync()
    {
        var failure = new OperationCanceledException("fault, not cancellation");
        var shape = new GraphicsShape<int>([]);
        var root = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.None, inputProjection: _ => 0);
        var contract = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.None);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<int> input = author.Input(new GraphicsInputStage<int, int>(root));
        GraphicsValue<int> output = author.StageAsync("fault", input, new GraphicsAsyncCpuStage<int, int>(contract, (_, _, _) => new(Task.FromException<int>(failure))));
        using GraphicsPipelineTemplate<int, int> template = author.Compile<int, int>(output);
        using var builder = new GraphicsPipelineBuilder();
        builder.Invoke(template, 0);
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        Task recording = plan.RecordAsync(commands).AsTask();
        Assert.Same(failure, await Assert.ThrowsAsync<OperationCanceledException>(() => recording));
        Assert.True(recording.IsFaulted);
        commands.Dispose();
    }

    /// <summary>Checks construction callbacks cannot reenter the parent author.</summary>
    [Fact]
    public void ChildRejectsParentConstructionReentry()
    {
        var shape = new GraphicsShape<int>([]);
        var root = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.None, inputProjection: _ => 0);
        var contract = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.None);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<int> input = author.Input(new GraphicsInputStage<int, int>(root));
        Assert.Throws<InvalidOperationException>(() => author.SubPipeline("child", input, child =>
        {
            author.Stage("reentrant", input, new GraphicsCpuStage<int, int>(contract, (_, value) => value));
            return child.Input;
        }));
    }

    /// <summary>Checks a retained intermediate value cannot escape a closed child.</summary>
    [Fact]
    public void ChildIntermediateCannotEscape()
    {
        var shape = new GraphicsShape<int>([]);
        var root = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.None, inputProjection: _ => 0);
        var contract = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.None);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<int> input = author.Input(new GraphicsInputStage<int, int>(root));
        GraphicsValue<int> escaped = default;
        author.SubPipeline("child", input, child =>
        {
            escaped = child.Stage("intermediate", child.Input, new GraphicsCpuStage<int, int>(contract, (_, value) => value));
            return child.Input;
        });
        Assert.Throws<ArgumentException>(() => author.Stage("escaped", escaped, new GraphicsCpuStage<int, int>(contract, (_, value) => value)));
    }

    /// <summary>Checks recursive use of a static construction callback is rejected before descent.</summary>
    [Fact]
    public void RecursiveChildDefinitionIsRejected()
    {
        var shape = new GraphicsShape<int>([]);
        var root = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.None, inputProjection: _ => 0);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<int> input = author.Input(new GraphicsInputStage<int, int>(root));
        Func<GraphicsSubPipeline<int>, GraphicsValue<int>>? definition = null;
        definition = child => child.SubPipeline("recursive", child.Input, definition!);
        Assert.Throws<InvalidOperationException>(() => author.SubPipeline("outer", input, definition));
    }
}
