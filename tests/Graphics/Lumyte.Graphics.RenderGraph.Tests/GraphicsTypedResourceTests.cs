using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks typed resource provenance and adapter lowering through real graph compilation.</summary>
public sealed class GraphicsTypedResourceTests
{
    private static TextureDesc Description => new() { Width = 16, Height = 16, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopySource | TextureUsage.CopyDestination };

    /// <summary>Checks native input acquisition and declared recording access resolve the same borrowed texture.</summary>
    [Fact]
    public void TypedRecordingResolvesDeclaredResource()
    {
        var descriptor = GraphicsResourceDescriptor.Texture(Description);
        var native = new GraphicsNativeResourceField<IGraphicsTexture, IGraphicsTexture>("image", descriptor, image => image, _ => new(TextureState.CopySource, new(PipelineStage.Copy, ResourceAccess.CopyRead)));
        var field = new GraphicsResourceField<Image, IGraphicsTexture>("image", descriptor, value => value.Texture);
        var shape = new GraphicsShape<Image>([field]);
        var root = new GraphicsStageContract<IGraphicsTexture, Image>(new([native]), shape, [new(field, GraphicsResourceSource.Field(native))], [], GraphicsStageEffects.None, inputProjection: projection => new(projection.Resource(native)));
        var contract = new GraphicsStageContract<Image, Image>(shape, shape, [new(field, GraphicsResourceSource.Field(field))], [new(field, GraphicsAccessKind.Read, TextureState.CopySource, new(PipelineStage.Copy, ResourceAccess.CopyRead), GraphicsResourceRange.Whole)], GraphicsStageEffects.None);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<Image> input = author.Input(new GraphicsInputStage<IGraphicsTexture, Image>(root));
        IGraphicsTexture? resolved = null;
        GraphicsValue<Image> output = author.Stage("read", input, new GraphicsRecordingStage<Image, Image>(contract, (context, image) =>
        {
            resolved = context.Resolve(image.Texture);
            return image;
        }));
        using GraphicsPipelineTemplate<IGraphicsTexture, Image> template = author.Compile<IGraphicsTexture, Image>(output);
        using var texture = new TestTexture { Usage = Description.Usage, MipLevels = 1, ArrayLayers = 1 };
        using var builder = new GraphicsPipelineBuilder();
        builder.Invoke(template, texture);
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        plan.Record(commands);
        Assert.Same(texture, resolved);
        Assert.False(texture.Disposed);
        commands.Dispose();
    }

    /// <summary>Checks normal typed invocation of a contract-compiled RenderGraphTemplateBuilder adapter.</summary>
    [Fact]
    public void ContractAdapterCopiesWithNormalTypedInvoke()
    {
        var graph = new RenderGraphTemplateBuilder();
        GraphicsTemplateTexture source = graph.InputTexture(Description, "source");
        GraphicsTemplateTexture destination = graph.InputTexture(Description, "destination");
        graph.AddPass("copy", context => context.Context.Commands.CopyTexture(new() { Texture = context.Context.GetTexture(context.Texture(source)), Width = 16, Height = 16 }, new() { Texture = context.Context.GetTexture(context.Texture(destination)), Width = 16, Height = 16 }))
            .UseTexture(source, TextureState.CopySource, new(PipelineStage.Copy, ResourceAccess.CopyRead))
            .UseTexture(destination, TextureState.CopyDestination, new(PipelineStage.Copy, ResourceAccess.CopyWrite));
        graph.MarkOutput(destination);
        var descriptor = GraphicsResourceDescriptor.Texture(Description);
        var sourceNative = new GraphicsNativeResourceField<Frame, IGraphicsTexture>("source", descriptor, frame => frame.Source, _ => new(TextureState.CopySource, new(PipelineStage.Copy, ResourceAccess.CopyRead)));
        var destinationNative = new GraphicsNativeResourceField<Frame, IGraphicsTexture>("destination", descriptor, frame => frame.Destination, _ => new(TextureState.CopyDestination, new(PipelineStage.Copy, ResourceAccess.CopyWrite)));
        GraphicsResourceField<Pair, IGraphicsTexture> sourceField = graph.TextureField<Pair>(source, pair => pair.Source);
        GraphicsResourceField<Pair, IGraphicsTexture> destinationField = graph.TextureField<Pair>(destination, pair => pair.Destination);
        var contract = new GraphicsStageContract<Frame, Pair>(new([sourceNative, destinationNative]), new([sourceField, destinationField]), [new(sourceField, GraphicsResourceSource.Field(sourceNative)), new(destinationField, GraphicsResourceSource.Field(destinationNative))], [], GraphicsStageEffects.None, inputProjection: projection => new(projection.Resource(sourceNative), projection.Resource(destinationNative)));
        using GraphicsPipelineTemplate<Frame, RenderGraphOutput> template = graph.Compile(new GraphicsInputStage<Frame, Pair>(contract));
        using var sourceTexture = new TestTexture { Usage = Description.Usage, MipLevels = 1, ArrayLayers = 1 };
        using var destinationTexture = new TestTexture { Usage = Description.Usage, MipLevels = 1, ArrayLayers = 1 };
        using var builder = new GraphicsPipelineBuilder();
        builder.Invoke(template, new Frame(sourceTexture, destinationTexture));
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        plan.Record(commands);
        Assert.Contains("texture-copy", commands.Events);
        commands.Dispose();
    }

    /// <summary>Checks a child terminal not contributing to the returned value completes before the parent.</summary>
    /// <returns>The asynchronous test operation.</returns>
    [Fact]
    public async Task ChildAllTerminalsPrecedeParentAsync()
    {
        var events = new List<string>();
        var shape = new GraphicsShape<int>([]);
        var root = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.None, inputProjection: _ => 1);
        var contract = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.None);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<int> input = author.Input(new GraphicsInputStage<int, int>(root));
        GraphicsValue<int> childResult = author.SubPipeline("child", input, child =>
        {
            GraphicsValue<int> result = child.Stage("result", child.Input, new GraphicsCpuStage<int, int>(contract, (_, value) => value));
            child.StageAsync("terminal", child.Input, new GraphicsAsyncCpuStage<int, int>(contract, async (_, value, _) =>
            {
                await Task.Yield();
                events.Add("terminal");
                return value;
            }));
            return result;
        });
        GraphicsValue<int> output = author.Stage("parent", childResult, new GraphicsRecordingStage<int, int>(contract, (_, value) =>
        {
            events.Add("parent");
            return value;
        }));
        using GraphicsPipelineTemplate<int, int> template = author.Compile<int, int>(output);
        using var builder = new GraphicsPipelineBuilder();
        builder.Invoke(template, 0);
        using CompiledGraphicsPipeline plan = builder.Compile();
        using var commands = new RecordingCommands();
        await plan.RecordAsync(commands);
        Assert.Equal(["terminal", "parent"], events);
        commands.Dispose();
    }

    /// <summary>Checks a logical resource from an unreturned child intermediate cannot be smuggled through an origin.</summary>
    [Fact]
    public void ChildIntermediateResourceCannotEscapeThroughLogicalOrigin()
    {
        var descriptor = GraphicsResourceDescriptor.Texture(Description);
        var field = new GraphicsResourceField<Image, IGraphicsTexture>("image", descriptor, value => value.Texture);
        var imageShape = new GraphicsShape<Image>([field]);
        var shape = new GraphicsShape<int>([]);
        var root = new GraphicsStageContract<int, int>(shape, shape, [], [], GraphicsStageEffects.None, inputProjection: _ => 0);
        var allocate = new GraphicsStageContract<int, Image>(shape, imageShape, [new(field, GraphicsResourceSource.Allocation(descriptor))], [], GraphicsStageEffects.None);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<int> input = author.Input(new GraphicsInputStage<int, int>(root));
        GraphicsResourceValue<IGraphicsTexture> escaped = default;
        author.SubPipeline("child", input, child =>
        {
            GraphicsValue<Image> intermediate = child.Stage("allocate", child.Input, new GraphicsCpuStage<int, Image>(allocate, (context, _) => new(context.Output(field))));
            escaped = intermediate.Resource(field);
            return child.Input;
        });
        var illegal = new GraphicsStageContract<int, Image>(shape, imageShape, [new(field, GraphicsResourceSource.Logical(escaped))], [], GraphicsStageEffects.None);
        Assert.Throws<ArgumentException>(() => author.Stage("escape", input, new GraphicsCpuStage<int, Image>(illegal, (context, _) => new(context.Output(field)))));
    }

    private sealed record Image(GraphicsResourceValue<IGraphicsTexture> Texture);

    private sealed record Pair(GraphicsResourceValue<IGraphicsTexture> Source, GraphicsResourceValue<IGraphicsTexture> Destination);

    private sealed record Frame(IGraphicsTexture Source, IGraphicsTexture Destination);
}
