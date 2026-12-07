using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks the extended borrowed lifetime required by cached native views.</summary>
public sealed class GraphicsSessionBorrowTests
{
    /// <summary>Releases old borrowed references on replacement and all references on reset.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task BorrowedImagesOutliveCachedViewsUntilReplacementOrResetAsync()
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
        GraphicsValue<Sample> output = author.Stage("sample", input, new GraphicsRecordingStage<Sample, Sample>(contract, (_, value) => value));
        using GraphicsPipelineTemplate<GraphicsStateInput<IGraphicsTexture>, Sample> template = author.Compile<GraphicsStateInput<IGraphicsTexture>, Sample>(output);
        using var first = new StrictTexture();
        using var second = new StrictTexture();
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using (var commands = new RecordingCommands())
        {
            await session.RecordAsync(template, first, commands);
        }

        Assert.Equal(1, first.Views);
        Assert.Throws<InvalidOperationException>(first.Dispose);
        using (var commands = new RecordingCommands())
        {
            await session.RecordAsync(template, second, commands);
        }

        Assert.Equal(0, first.Views);
        first.Dispose();
        Assert.Equal(1, second.Views);
        Assert.Throws<InvalidOperationException>(second.Dispose);
        await session.ResetAsync();
        Assert.Equal(0, second.Views);
        second.Dispose();
    }

    private sealed record Sample(GraphicsResourceValue<IGraphicsTexture> Image);

    private sealed class StrictTexture : IGraphicsTexture
    {
        public uint Width => 4;

        public uint Height => 4;

        public uint MipLevels => 1;

        public uint ArrayLayers => 1;

        public TextureFormat Format => TextureFormat.Rgba8Unorm;

        public TextureUsage Usage => TextureUsage.Sampled;

        internal int Views { get; private set; }

        public (uint Width, uint Height) GetMipSize(uint mipLevel) => (4, 4);

        public IGraphicsTextureView CreateView(TextureViewDesc? desc = null)
        {
            Views++;
            return new StrictView(this);
        }

        public void Dispose()
        {
            if (Views != 0)
            {
                throw new InvalidOperationException("Release dependent native views before the image.");
            }
        }

        private sealed class StrictView(StrictTexture texture) : IGraphicsTextureView
        {
            private bool _disposed;

            public IGraphicsTexture Texture => texture;

            public TextureViewInfo Info => new() { Format = texture.Format, Dimension = TextureViewDimension.D2, BaseMipLevel = 0, BaseArrayLayer = 0, MipLevelCount = 1, ArrayLayerCount = 1 };

            public void Dispose()
            {
                if (!_disposed)
                {
                    texture.Views--;
                    _disposed = true;
                }
            }
        }
    }
}
