using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Exercises finite static view recipes before native allocation and during scoped recording.</summary>
public sealed class GraphicsDeclaredViewTests
{
    /// <summary>Rejects expanded invocation totals even when each template is independently below the limit.</summary>
    [Fact]
    public void TwoInvocationsReserveViewsBeforeAnyNativeAllocation()
    {
        using GraphicsPipelineTemplate<int, Image> template = Build(2049, null);
        var device = new TestDevice();
        using var builder = new GraphicsPipelineBuilder(device);
        builder.Invoke(template, 0);
        Assert.Equal(0, device.Textures);
        Assert.Throws<InvalidOperationException>(() => builder.Invoke(template, 1));
        Assert.Equal(0, device.Textures);
        Assert.Equal(0, device.Buffers);
        Assert.False(builder.IsBuilding);
        Assert.Throws<InvalidOperationException>(() => builder.Compile());
    }

    /// <summary>Checks exact recipes, foreign resource rejection, view sharing and callback expiry.</summary>
    [Fact]
    public void RecordingCannotCreateForeignOrUndeclaredViews()
    {
        IGraphicsTextureView? borrowed = null;
        GraphicsRecordingStageContext? escaped = null;
        using GraphicsPipelineTemplate<int, Image> template = Build(1, (context, image) =>
        {
            escaped = context;
            var declared = new TextureViewDesc { BaseArrayLayer = 0, ArrayLayerCount = 1, MipLevelCount = 1 };
            borrowed = context.CreateTextureView(image.Texture, declared);
            Assert.Same(borrowed, context.CreateTextureView(image.Texture, declared));
            Assert.Throws<ArgumentException>(() => context.CreateTextureView(image.Texture, declared with { BaseArrayLayer = 1 }));
            Assert.Throws<ArgumentException>(() => context.CreateTextureView(default, declared));
        });
        var device = new TestDevice();
        using var builder = new GraphicsPipelineBuilder(device);
        builder.Invoke(template, 0);
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        plan.Record(commands);
        Assert.NotNull(borrowed);
        Assert.Throws<InvalidOperationException>(() => escaped!.CreateTextureView(default));
        Assert.DoesNotContain("view", device.Lifetime);
        commands.Dispose();
        plan.Dispose();
        Assert.Equal(1, device.Lifetime.Count(value => value == "view"));
    }

    /// <summary>Checks encoder creation failure does not prematurely release plan-owned views.</summary>
    [Fact]
    public void EncoderFailureRetainsViewsUntilCommandsAreDiscarded()
    {
        using GraphicsPipelineTemplate<int, Image> template = Build(1, (context, image) => context.BeginRenderPass(new()
        {
            ColorAttachments = [new() { Texture = image.Texture, ViewDesc = new() { ArrayLayerCount = 1, MipLevelCount = 1 }, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }],
        }));
        var device = new TestDevice();
        using var builder = new GraphicsPipelineBuilder(device);
        builder.Invoke(template, 0);
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        Assert.Throws<NotSupportedException>(() => plan.Record(commands));
        Assert.DoesNotContain("view", device.Lifetime);
        Assert.Throws<InvalidOperationException>(() => plan.Dispose());
        commands.Dispose();
        plan.Dispose();
        Assert.Contains("view", device.Lifetime);
    }

    private static GraphicsPipelineTemplate<int, Image> Build(int views, Action<GraphicsRecordingStageContext, Image>? record)
    {
        var descriptor = GraphicsResourceDescriptor.Texture(new() { Width = 4, Height = 4, ArrayLayers = 2049, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment });
        var field = new GraphicsResourceField<Image, IGraphicsTexture>("image", descriptor, image => image.Texture);
        var shape = new GraphicsShape<Image>([field]);
        var cpu = new GraphicsShape<int>([]);
        var input = new GraphicsInputStage<int, int>(new(cpu, cpu, [], [], GraphicsStageEffects.None, inputProjection: _ => 0));
        var allocation = new GraphicsStageContract<int, Image>(cpu, shape, [new(field, GraphicsResourceSource.Allocation(descriptor))], [], GraphicsStageEffects.None);
        GraphicsResourceAccess[] accesses = Enumerable.Range(0, views).Select(layer => new GraphicsResourceAccess(field, GraphicsAccessKind.Write, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), new(new TextureViewDesc { BaseArrayLayer = checked((uint)layer), ArrayLayerCount = 1, MipLevelCount = 1 }), discard: true)).ToArray();
        var recording = new GraphicsStageContract<Image, Image>(shape, shape, [new(field, GraphicsResourceSource.Field(field))], accesses, GraphicsStageEffects.None);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<int> source = author.Input(input);
        GraphicsValue<Image> image = author.Stage("allocate-image", source, new GraphicsCpuStage<int, Image>(allocation, (context, _) => new(context.Output(field))));
        GraphicsValue<Image> result = author.Stage("record-image", image, new GraphicsRecordingStage<Image, Image>(recording, (context, value) =>
        {
            record?.Invoke(context, value);
            return value;
        }));
        return author.Compile<int, Image>(result);
    }

    private sealed record Image(GraphicsResourceValue<IGraphicsTexture> Texture);
}
