using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Exercises session ownership through ordinary public template recording.</summary>
public sealed class GraphicsPipelineSessionTests
{
    /// <summary>Checks layout validation, serial history publication and reset destruction.</summary>
    /// <returns>The asynchronous test operation.</returns>
    [Fact]
    public async Task HistoryPublishesAndResetRecreatesAsync()
    {
        var device = new TestDevice();
        var layout = new GraphicsSessionLayoutBuilder();
        TextureDesc description = new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination };
        GraphicsHistoryTextureSlot history = layout.HistoryTexture("history", description);
        await using var session = new GraphicsPipelineSession(device, layout.Build(), new());
        GraphicsStateContext? last = null;
        var targets = new List<IGraphicsTexture>();
        var reads = new List<bool>();
        var value = new GraphicsInputField<GraphicsStateInput<int>, int>("input", frame =>
        {
            last = frame.State;
            reads.Add(frame.State.Read(history).HasValue);
            targets.Add(frame.State.WriteTarget(history).Texture);
            if (frame.Input < 0)
            {
                throw new InvalidOperationException("Simulated recording failure.");
            }

            return frame.Input;
        });
        var descriptor = GraphicsResourceDescriptor.Texture(description);
        var native = new GraphicsNativeResourceField<GraphicsStateInput<int>, IGraphicsTexture>("target", descriptor, frame => frame.State.WriteTarget(history).Texture, frame => new(frame.State.WriteTarget(history).State, frame.State.WriteTarget(history).Scope));
        var field = new GraphicsResourceField<Sample, IGraphicsTexture>("image", descriptor, sample => sample.Image);
        var shape = new GraphicsShape<Sample>([field]);
        var contract = new GraphicsStageContract<GraphicsStateInput<int>, Sample>(new([value, native]), shape, [new(field, GraphicsResourceSource.Field(native))], [], GraphicsStageEffects.None, inputProjection: projection => new(projection.Resource(native)));
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<Sample> input = author.Input(new GraphicsInputStage<GraphicsStateInput<int>, Sample>(contract));
        var write = new GraphicsStageContract<Sample, Sample>(shape, shape, [new(field, GraphicsResourceSource.Field(field))], [new(field, GraphicsAccessKind.Write, TextureState.CopyDestination, new(PipelineStage.Copy, ResourceAccess.CopyWrite), GraphicsResourceRange.Whole, discard: true)], GraphicsStageEffects.None);
        GraphicsValue<Sample> output = author.Stage("write", input, new GraphicsRecordingStage<Sample, Sample>(write, (_, sample) => sample));
        using GraphicsPipelineTemplate<GraphicsStateInput<int>, Sample> template = author.Compile<GraphicsStateInput<int>, Sample>(output);
        for (int i = 0; i < 3; i++)
        {
            using var commands = new RecordingCommands();
            await session.RecordAsync(template, i, commands);
        }

        Assert.Equal([false, true, true], reads);
        Assert.Same(targets[0], targets[2]);
        Assert.NotSame(targets[0], targets[1]);
        Assert.Equal(2, device.Textures);
        Assert.Throws<InvalidOperationException>(() => last!.Read(history));
        using (var failed = new RecordingCommands())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => session.RecordAsync(template, -1, failed).AsTask());
        }

        using (var rejected = new RecordingCommands())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => session.RecordAsync(template, 0, rejected).AsTask());
        }

        await session.ResetAsync();
        Assert.All(targets, texture => Assert.True(((TestTexture)texture).Disposed));
        using var next = new RecordingCommands();
        await session.RecordAsync(template, 0, next);
        Assert.False(reads[^1]);
        Assert.Equal(3, device.Textures);
    }

    /// <summary>Checks resident capacity is rejected before native allocation.</summary>
    /// <returns>The asynchronous test operation.</returns>
    [Fact]
    public async Task HistoryBudgetRejectsBeforeAllocationAsync()
    {
        var device = new TestDevice();
        var layout = new GraphicsSessionLayoutBuilder();
        layout.HistoryTexture("history", new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination });
        await using var session = new GraphicsPipelineSession(device, layout.Build(), new() { MaxResidentBytes = 1 });
        var shape = new GraphicsShape<int>([]);
        var root = new GraphicsStageContract<GraphicsStateInput<int>, int>(new([]), shape, [], [], GraphicsStageEffects.None, inputProjection: _ => 0);
        var author = new GraphicsPipelineTemplateBuilder();
        using GraphicsPipelineTemplate<GraphicsStateInput<int>, int> template = author.Compile<GraphicsStateInput<int>, int>(author.Input(new GraphicsInputStage<GraphicsStateInput<int>, int>(root)));
        using var commands = new RecordingCommands();
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RecordAsync(template, 0, commands).AsTask());
        Assert.Equal(0, device.Textures);
        await session.ResetAsync();
    }

    /// <summary>Checks same-input table identity reuse and remapping into fresh invocation guards.</summary>
    /// <returns>The asynchronous test operation.</returns>
    [Fact]
    public async Task SampledTableRetainsNativeIdentityAsync()
    {
        var device = new TestDevice();
        TextureDesc description = new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.Sampled };
        var descriptor = GraphicsResourceDescriptor.Texture(description);
        var native = new GraphicsNativeResourceField<GraphicsStateInput<IGraphicsTexture>, IGraphicsTexture>("source", descriptor, frame => frame.Input, _ => new(TextureState.Sampled, new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead)));
        var field = new GraphicsResourceField<Sample, IGraphicsTexture>("image", descriptor, sample => sample.Image);
        var shape = new GraphicsShape<Sample>([field]);
        var root = new GraphicsStageContract<GraphicsStateInput<IGraphicsTexture>, Sample>(new([native]), shape, [new(field, GraphicsResourceSource.Field(native))], [], GraphicsStageEffects.None, inputProjection: projection => new(projection.Resource(native)));
        TextureViewDesc view = new() { MipLevelCount = 1, ArrayLayerCount = 1 };
        var contract = new GraphicsStageContract<Sample, Sample>(shape, shape, [new(field, GraphicsResourceSource.Field(field))], [new(field, GraphicsAccessKind.Read, TextureState.Sampled, new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead), new(view))], GraphicsStageEffects.None, references: [GraphicsReferenceRequirement.Texture(field, view)]);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<Sample> input = author.Input(new GraphicsInputStage<GraphicsStateInput<IGraphicsTexture>, Sample>(root));
        int recordings = 0;
        GraphicsValue<Sample> output = author.Stage("sample", input, new GraphicsRecordingStage<Sample, Sample>(contract, (context, sample) =>
        {
            Assert.NotNull(context.Resolve(sample.Image));
            recordings++;
            return sample;
        }));
        using GraphicsPipelineTemplate<GraphicsStateInput<IGraphicsTexture>, Sample> template = author.Compile<GraphicsStateInput<IGraphicsTexture>, Sample>(output);
        using IGraphicsTexture first = device.CreateTexture(description);
        using IGraphicsTexture second = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        for (int i = 0; i < 2; i++)
        {
            using var commands = new RecordingCommands();
            await session.RecordAsync(template, first, commands);
        }

        Assert.Single(device.Tables);
        IArgumentTable retained = device.Tables[0];
        using (var commands = new RecordingCommands())
        {
            await session.RecordAsync(template, second, commands);
        }

        Assert.Equal(2, device.Tables.Count);
        Assert.NotSame(retained, device.Tables[1]);
        Assert.Equal(3, recordings);
    }

    /// <summary>Checks unused destinations stay absent and failed disposal retries only outstanding owners.</summary>
    /// <returns>The asynchronous test operation.</returns>
    [Fact]
    public async Task UnusedHistoryDoesNotPublishAndDisposalRetriesAsync()
    {
        var device = new TestDevice();
        var layout = new GraphicsSessionLayoutBuilder();
        GraphicsHistoryTextureSlot history = layout.HistoryTexture("history", new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination });
        var session = new GraphicsPipelineSession(device, layout.Build(), new());
        TestTexture? target = null;
        var hasValues = new List<bool>();
        var value = new GraphicsInputField<GraphicsStateInput<int>, int>("value", frame =>
        {
            hasValues.Add(frame.State.Read(history).HasValue);
            target = (TestTexture)frame.State.WriteTarget(history).Texture;
            return frame.Input;
        });
        var root = new GraphicsStageContract<GraphicsStateInput<int>, int>(new([value]), new([]), [], [], GraphicsStageEffects.None, inputProjection: projection => projection.Value(value));
        var author = new GraphicsPipelineTemplateBuilder();
        using GraphicsPipelineTemplate<GraphicsStateInput<int>, int> template = author.Compile<GraphicsStateInput<int>, int>(author.Input(new GraphicsInputStage<GraphicsStateInput<int>, int>(root)));
        for (int i = 0; i < 2; i++)
        {
            using var commands = new RecordingCommands();
            await session.RecordAsync(template, i, commands);
        }

        Assert.Equal([false, false], hasValues);
        Assert.Equal(1, device.Textures);
        target!.DisposeFailuresRemaining = 1;
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.DisposeAsync().AsTask());
        Assert.Equal(1, target.DisposeAttempts);
        await session.DisposeAsync();
        Assert.Equal(2, target.DisposeAttempts);
        await session.DisposeAsync();
        Assert.Equal(2, target.DisposeAttempts);
    }

    private sealed record Sample(GraphicsResourceValue<IGraphicsTexture> Image);
}
