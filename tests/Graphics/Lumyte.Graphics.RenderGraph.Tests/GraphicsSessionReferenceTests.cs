using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks cached native references never extend invocation lifetimes.</summary>
public sealed class GraphicsSessionReferenceTests
{
    /// <summary>Checks metadata and element projections expire despite native table reuse.</summary>
    /// <returns>The asynchronous test operation.</returns>
    [Fact]
    public async Task CachedReferencesExpireBetweenInvocationsAsync()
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
        var references = new List<IGpuRef<IGraphicsTextureView>>();
        var elements = new List<IGpuRef<IGraphicsTextureView>>();
        var tables = new List<object>();
        GraphicsValue<Sample> output = author.Stage("sample", input, new GraphicsCpuStage<Sample, Sample>(contract, (context, sample) =>
        {
            IGpuRef<IGraphicsTextureView> current = context.TextureReference(sample.Image, view);
            Assert.Equal(1UL, current.Count);
            Assert.Equal(1UL, current.GetElement(0).Count);
            tables.Add(((IShaderReference)current).Table);
            foreach (IGpuRef<IGraphicsTextureView> old in references.Concat(elements))
            {
                Assert.Throws<InvalidOperationException>(() => old.Count);
                Assert.Throws<InvalidOperationException>(() => old.GetElement(0));
                AssertExpiredMetadata((IShaderReference)old);
            }

            references.Add(current);
            elements.Add(current.GetElement(0));
            return sample;
        }));
        using GraphicsPipelineTemplate<GraphicsStateInput<IGraphicsTexture>, Sample> template = author.Compile<GraphicsStateInput<IGraphicsTexture>, Sample>(output);
        using IGraphicsTexture texture = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        for (int i = 0; i < 2; i++)
        {
            using var commands = new RecordingCommands();
            await session.RecordAsync(template, texture, commands);
        }

        Assert.Single(device.Tables);
        Assert.Same(tables[0], tables[1]);
        Assert.NotSame(references[0], references[1]);
        AssertExpiredMetadata((IShaderReference)references[0]);
        AssertExpiredMetadata((IShaderReference)elements[0]);
    }

    private static void AssertExpiredMetadata(IShaderReference reference)
    {
        Assert.Throws<InvalidOperationException>(() => reference.Table);
        Assert.Throws<InvalidOperationException>(() => reference.Resource);
        Assert.Throws<InvalidOperationException>(() => reference.BufferAccess);
        Assert.Throws<InvalidOperationException>(() => reference.Slot);
        Assert.Throws<InvalidOperationException>(() => reference.OffsetInBytes);
        Assert.Throws<InvalidOperationException>(() => reference.SizeInBytes);
        Assert.Throws<InvalidOperationException>(() => reference.RegistrationOffsetInBytes);
        Assert.Throws<InvalidOperationException>(() => reference.RegistrationSizeInBytes);
        Assert.Throws<InvalidOperationException>(() => reference.Count);
    }

    private sealed record Sample(GraphicsResourceValue<IGraphicsTexture> Image);
}
