using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks precompile dependency identity, stable ordering and validation failure ordering.</summary>
public sealed class GraphicsPrecompileStorageTests
{
    /// <summary>Duplicate edges consume no additional capacity and fan-in preserves first declaration order.</summary>
    [Fact]
    public void DependenciesKeepDenseOwnerIdentityAndStableUniqueOrder()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplatePass[] passes = Enumerable.Range(0, 10).Select(index => author.AddPass($"pass-{index}", _ => { })).ToArray();
        int[] order = [6, 1, 7, 2, 8, 3, 4, 0];
        foreach (int index in order)
        {
            passes[9].DependsOn(passes[index]).DependsOn(passes[index]);
        }

        for (int index = 0; index < 300000; index++)
        {
            passes[9].DependsOn(passes[6]);
        }

        var foreign = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplatePass sameIndex = foreign.AddPass("foreign", _ => { });
        Assert.Throws<ArgumentException>(() => passes[9].DependsOn(sameIndex));
        Assert.Throws<ArgumentException>(() => passes[9].DependsOn(passes[9]));
        Assert.Throws<ArgumentNullException>(() => passes[9].DependsOn(null!));
        using GraphicsPipelineTemplate template = author.Compile();
        Assert.Equal(order, template.Passes[9].Dependencies);
        Assert.Throws<ObjectDisposedException>(() => passes[9].DependsOn(passes[0]));
    }

    /// <summary>Owner and duplicate checks remain ahead of access validation and failed calls do not publish uses.</summary>
    [Fact]
    public void TextureDeclarationFailureOrderAndRetryRemainStable()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        var foreign = new GraphicsPipelineTemplateBuilder();
        TextureDesc description = new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopySource | TextureUsage.CopyDestination | TextureUsage.Sampled };
        GraphicsTemplateTexture texture = author.CreateTexture(description);
        GraphicsTemplateTexture other = foreign.CreateTexture(description);
        GraphicsTemplatePass pass = author.AddPass("copy", _ => { });
        Assert.Equal("texture", Assert.Throws<ArgumentException>(() => pass.UseTexture(other, TextureState.Undefined, default)).ParamName);
        Assert.Equal("state", Assert.Throws<ArgumentException>(() => pass.UseTexture(texture, TextureState.Undefined, default)).ParamName);
        Assert.Throws<ArgumentException>(() => pass.UseTexture(texture, TextureState.CopySource, new(PipelineStage.ColorOutput, ResourceAccess.CopyRead)));
        Assert.Throws<ArgumentException>(() => pass.UseTexture(texture, TextureState.CopySource, new(PipelineStage.Copy, ResourceAccess.CopyRead), discard: true));
        pass.UseTexture(texture, TextureState.CopySource, new(PipelineStage.Copy, ResourceAccess.CopyRead));
        ArgumentException duplicate = Assert.Throws<ArgumentException>(() => pass.UseTexture(texture, TextureState.Undefined, default));
        Assert.StartsWith("Combine accesses for one texture.", duplicate.Message, StringComparison.Ordinal);
        using GraphicsPipelineTemplate snapshot = author.Compile();
        Assert.Single(Assert.Single(snapshot.Passes).Uses);
    }

    /// <summary>Sampled-view validation keeps its shader-read precheck before scope validation.</summary>
    [Fact]
    public void ExactViewValidationPrecedesScopeAndDoesNotPublishFailure()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplateTexture texture = author.CreateTexture(new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.Sampled });
        GraphicsTemplatePass pass = author.AddPass("read", _ => { });
        ArgumentException invalid = Assert.Throws<ArgumentException>(() => pass.UseTextureView(texture, new(), new(PipelineStage.None, ResourceAccess.CopyRead)));
        Assert.Equal("Exact argument views require sampled shader-read access.", invalid.Message);
        pass.UseTextureView(texture, new(), new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead));
        using GraphicsPipelineTemplate snapshot = author.Compile();
        Assert.Single(Assert.Single(snapshot.Passes).Uses);
    }

    /// <summary>An output origin replacing the same field must override input correspondence for declared accesses.</summary>
    [Fact]
    public void OutputOriginOverridesMatchingInputFieldWithoutMutatingInputValue()
    {
        var descriptor = GraphicsResourceDescriptor.Buffer(new BufferDesc<uint> { Count = 16, Usage = BufferUsage.CopySource | BufferUsage.CopyDestination });
        var native = new GraphicsNativeResourceField<IGraphicsBuffer<uint>, IGraphicsBuffer<uint>>("native", descriptor, value => value, _ => new(TextureState.Undefined, default));
        var field = new GraphicsResourceField<BufferValue, IGraphicsBuffer<uint>>("storage", descriptor, value => value.Buffer);
        var shape = new GraphicsShape<BufferValue>([field]);
        var root = new GraphicsStageContract<IGraphicsBuffer<uint>, BufferValue>(new([native]), shape, [new(field, GraphicsResourceSource.Field(native))], [], GraphicsStageEffects.None, inputProjection: projection => new(projection.Resource(native)));
        var replacement = new GraphicsStageContract<BufferValue, BufferValue>(shape, shape, [new(field, GraphicsResourceSource.Allocation(descriptor))], [new(field, GraphicsAccessKind.Write, TextureState.Undefined, new(PipelineStage.Copy, ResourceAccess.CopyWrite), GraphicsResourceRange.Whole)], GraphicsStageEffects.None);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<BufferValue> input = author.Input(new GraphicsInputStage<IGraphicsBuffer<uint>, BufferValue>(root));
        object original = input.Resource(field).Resource!.Symbol;
        GraphicsValue<BufferValue> output = author.Stage("replace", input, new GraphicsCpuStage<BufferValue, BufferValue>(replacement, (context, _) => new(context.Output(field))));
        object replaced = output.Resource(field).Resource!.Symbol;
        Assert.NotSame(original, replaced);
        Assert.Same(original, input.Resource(field).Resource!.Symbol);
        using GraphicsPipelineTemplate<IGraphicsBuffer<uint>, BufferValue> template = author.Compile<IGraphicsBuffer<uint>, BufferValue>(output);
        Assert.Same(replaced, Assert.Single(Assert.Single(template.Definition.Passes).StorageUses).Storage);
    }

    /// <summary>Range, whole-discard, scope and raw usage checks retain their original precedence.</summary>
    [Fact]
    public void RawStorageValidationRetainsFailureOrder()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplateBuffer<uint> buffer = author.InputBuffer(new BufferDesc<uint> { Count = 16, Usage = BufferUsage.CopySource });
        GraphicsTemplatePass pass = author.AddPass("read", _ => { });
        BarrierScope read = new(PipelineStage.Copy, ResourceAccess.CopyRead);
        Assert.Equal("offset", Assert.Throws<ArgumentOutOfRangeException>(() => pass.UseBuffer(buffer, read, 17, 0, true)).ParamName);
        Assert.Equal("Discard requires the entire buffer.", Assert.Throws<ArgumentException>(() => pass.UseBuffer(buffer, read, 0, 0, true)).Message);
        Assert.Equal("count", Assert.Throws<ArgumentOutOfRangeException>(() => pass.UseBuffer(buffer, read, 0, 0)).ParamName);
        Assert.Equal("Buffer usage or memory conflicts with its access.", Assert.Throws<ArgumentException>(() => pass.UseBuffer(buffer, new(PipelineStage.Copy, ResourceAccess.CopyWrite))).Message);
        Assert.Equal("discard", Assert.Throws<ArgumentException>(() => pass.UseBuffer(buffer, read, discard: true)).ParamName);
        pass.UseBuffer(buffer, read);
        using GraphicsPipelineTemplate snapshot = author.Compile();
        Assert.Single(Assert.Single(snapshot.Passes).StorageUses);
    }

    /// <summary>Typed shader-data validators preserve the memory-specific access matrix without allocation.</summary>
    [Fact]
    public void ShaderDataValidationRetainsMemoryAccessRules()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        var artifact = ShaderArtifact.PackTarget(ShaderTarget.Wgsl, ShaderStage.Compute, "main", "metadata", [1], "{}");
        GraphicsTemplateShaderDataBuffer<TestShaderData> data = author.ShaderDataBuffer<TestShaderData>(artifact, 4, input: true);
        GraphicsTemplatePass pass = author.AddPass("write", _ => { });
        BarrierScope write = new(PipelineStage.Copy, ResourceAccess.CopyWrite);
        Assert.Equal("Discard requires the entire buffer.", Assert.Throws<ArgumentException>(() => pass.UseShaderDataBuffer(data, write, 0, 0, true)).Message);
        Assert.Equal("count", Assert.Throws<ArgumentOutOfRangeException>(() => pass.UseShaderDataBuffer(data, write, 0, 0)).ParamName);
        Assert.Equal("Shader data access conflicts with its memory preference.", Assert.Throws<ArgumentException>(() => pass.UseShaderDataBuffer(data, new(PipelineStage.ComputeShader, ResourceAccess.ShaderWrite))).Message);
        pass.UseShaderDataBuffer(data, write, discard: true);
        using GraphicsPipelineTemplate snapshot = author.Compile();
        Assert.Single(Assert.Single(snapshot.Passes).StorageUses);
    }

    private sealed record BufferValue(GraphicsResourceValue<IGraphicsBuffer<uint>> Buffer);
}
