using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Regressions for partial reset and nonexecuting CPU history declarations.</summary>
public sealed class GraphicsSessionReviewTests
{
    /// <summary>Partial destructive reset blocks recording until cleanup can finish.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task PartialResetFailureRequiresSuccessfulResetBeforeRecordingAsync()
    {
        var device = new TestDevice();
        var layout = new GraphicsSessionLayoutBuilder();
        TextureDesc description = new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination };
        GraphicsHistoryTextureSlot history = layout.HistoryTexture("history", description);
        var targets = new List<TestTexture>();
        using GraphicsPipelineTemplate<GraphicsStateInput<int>, int> template = CreateTemplate(history, description, targets, [], cpuOnly: false);
        await using var session = new GraphicsPipelineSession(device, layout.Build(), new());
        for (int i = 0; i < 2; i++)
        {
            using var commands = new RecordingCommands();
            await session.RecordAsync(template, i, commands);
        }

        targets[0].DisposeFailuresRemaining = 1;
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ResetAsync().AsTask());
        Assert.True(targets[1].Disposed);
        using (var rejected = new RecordingCommands())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => session.RecordAsync(template, 2, rejected).AsTask());
        }

        await session.ResetAsync();
        Assert.Equal(1, targets[1].DisposeAttempts);
        using var recovered = new RecordingCommands();
        await session.RecordAsync(template, 3, recovered);
        Assert.NotSame(targets[0], targets[^1]);
        Assert.False(targets[^1].Disposed);
    }

    /// <summary>A CPU-only CopyWrite declaration does not produce valid GPU history.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task CpuOnlyTextureWriteDoesNotPublishHistoryAsync()
    {
        var device = new TestDevice();
        var layout = new GraphicsSessionLayoutBuilder();
        TextureDesc description = new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination };
        GraphicsHistoryTextureSlot history = layout.HistoryTexture("history", description);
        var reads = new List<bool>();
        using GraphicsPipelineTemplate<GraphicsStateInput<int>, int> template = CreateTemplate(history, description, [], reads, cpuOnly: true);
        await using var session = new GraphicsPipelineSession(device, layout.Build(), new());
        for (int i = 0; i < 2; i++)
        {
            using var commands = new RecordingCommands();
            await session.RecordAsync(template, i, commands);
        }

        Assert.Equal([false, false], reads);
        Assert.Equal(1, device.Textures);
    }

    private static GraphicsPipelineTemplate<GraphicsStateInput<int>, int> CreateTemplate(GraphicsHistoryTextureSlot history, TextureDesc description, List<TestTexture> targets, List<bool> reads, bool cpuOnly)
    {
        var descriptor = GraphicsResourceDescriptor.Texture(description);
        var native = new GraphicsNativeResourceField<GraphicsStateInput<int>, IGraphicsTexture>(
            "target",
            descriptor,
            frame =>
        {
            reads.Add(frame.State.Read(history).HasValue);
            var texture = (TestTexture)frame.State.WriteTarget(history).Texture;
            targets.Add(texture);
            return texture;
        },
            frame => new(frame.State.WriteTarget(history).State, frame.State.WriteTarget(history).Scope));
        var field = new GraphicsResourceField<Payload, IGraphicsTexture>("image", descriptor, value => value.Image);
        var shape = new GraphicsShape<Payload>([field]);
        var root = new GraphicsStageContract<GraphicsStateInput<int>, Payload>(new([native]), shape, [new(field, GraphicsResourceSource.Field(native))], [], GraphicsStageEffects.None, inputProjection: projection => new(projection.Resource(native)));
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<Payload> input = author.Input(new GraphicsInputStage<GraphicsStateInput<int>, Payload>(root));
        var write = new GraphicsStageContract<Payload, int>(shape, new([]), [], [new(field, GraphicsAccessKind.Write, TextureState.CopyDestination, new(PipelineStage.Copy, ResourceAccess.CopyWrite), GraphicsResourceRange.Whole, discard: true)], GraphicsStageEffects.Observable);
        GraphicsValue<int> output = cpuOnly
            ? author.Stage("cpu", input, new GraphicsCpuStage<Payload, int>(write, (_, _) => 0))
            : author.Stage("record", input, new GraphicsRecordingStage<Payload, int>(write, (_, _) => 0));
        return author.Compile<GraphicsStateInput<int>, int>(output);
    }

    private sealed record Payload(GraphicsResourceValue<IGraphicsTexture> Image);
}
