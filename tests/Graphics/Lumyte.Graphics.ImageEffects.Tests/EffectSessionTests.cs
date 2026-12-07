using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.ImageEffects.Tests;

/// <summary>Counts actual standard effect asset creation while fresh frames are rebound.</summary>
public sealed class EffectSessionTests
{
    /// <summary>Checks standard effect shaders, pipeline and temporary target survive repeated recordings.</summary>
    /// <returns>The asynchronous test operation.</returns>
    [Fact]
    public async Task StandardEffectRetainsNativeOwnersAsync()
    {
        var device = new CpuGraphicsDevice();
        TextureDesc description = new() { Width = 8, Height = 8, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.Sampled | TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using IGraphicsTexture source = device.CreateTexture(description);
        var descriptor = GraphicsResourceDescriptor.Texture(description);
        var native = new GraphicsNativeResourceField<GraphicsStateInput<IGraphicsTexture>, IGraphicsTexture>("source", descriptor, frame => frame.Input, _ => new(TextureState.Sampled, new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead)));
        var field = new GraphicsResourceField<EffectStageData, IGraphicsTexture>("image", descriptor, data => data.Images[0]);
        var shape = new GraphicsShape<EffectStageData>([field]);
        var root = new GraphicsStageContract<GraphicsStateInput<IGraphicsTexture>, EffectStageData>(new([native]), shape, [new(field, GraphicsResourceSource.Field(native))], [], GraphicsStageEffects.None, inputProjection: projection => new(device, null, [projection.Resource(native)]));
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<EffectStageData> input = author.Input(new GraphicsInputStage<GraphicsStateInput<IGraphicsTexture>, EffectStageData>(root));
        var context = new EffectTemplateContext(EffectColorSemantic.SceneLinear, input);
        var image = EffectTemplateImage.FromStage(input, field, new(0, 0, 8, 8), EffectColorSemantic.SceneLinear);
        EffectTemplateImage output = new OpacityEffect(0.5f).DeclarePasses(context, author, [image]);
        using GraphicsPipelineTemplate<GraphicsStateInput<IGraphicsTexture>, EffectStageData> template = author.Compile<GraphicsStateInput<IGraphicsTexture>, EffectStageData>(output.Value);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using (IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new()))
        {
            await session.RecordAsync(template, source, commands);
        }

        CpuGraphicsCounters first = device.Counters;
        Assert.Equal(2, first.ShaderCreates);
        Assert.Equal(1, first.PipelineCreates);
        Assert.Equal(2, first.TextureCreates);
        using (IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new()))
        {
            await session.RecordAsync(template, source, commands);
        }

        CpuGraphicsCounters second = device.Counters;
        Assert.Equal(first.ShaderCreates, second.ShaderCreates);
        Assert.Equal(first.PipelineCreates, second.PipelineCreates);
        Assert.Equal(first.TextureCreates, second.TextureCreates);
        Assert.Equal(first.BufferCreates, second.BufferCreates);
        Assert.Equal(first.Draws + 1, second.Draws);
        using IGraphicsTexture replacement = device.CreateTexture(description);
        using (IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new()))
        {
            await session.RecordAsync(template, replacement, commands);
        }

        Assert.Equal(first.ShaderCreates, device.Counters.ShaderCreates);
        Assert.Equal(first.PipelineCreates, device.Counters.PipelineCreates);
        await session.DisposeAsync();
        replacement.Dispose();
        source.Dispose();
        device.Dispose();
    }
}
