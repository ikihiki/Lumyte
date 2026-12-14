using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks ownership of immutable metadata across the adapter boundary.</summary>
public sealed partial class GraphicsAdapterOwnershipTests
{
    /// <summary>Detached topology survives independent admission gates; caller-owned correspondence is copied.</summary>
    [Fact]
    public void FrozenMetadataAndFieldCorrespondenceRemainIndependentOfAuthor()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplateParameter<GraphicsInvocationState> parameter = author.Parameter<GraphicsInvocationState>();
        GraphicsTemplateTexture input = author.InputTexture(new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopySource });
        GraphicsTemplatePass pass = author.AddPass("observe", _ => { }).KeepAlive();
        using GraphicsPipelineTemplate snapshot = author.Compile();
        var field = new GraphicsResourceField<int, IGraphicsTexture>("input", GraphicsResourceDescriptor.Texture(input.Description), _ => throw new NotSupportedException());
        var fields = new Dictionary<GraphicsResourceField, object> { [field] = input };
        var declaration = new GraphicsAdapterDeclaration<int, int>(snapshot, parameter, fields);
        fields.Clear();
        Assert.Same(input, declaration.Fields()[field]);
        Assert.Throws<NotSupportedException>(() => ((IDictionary<GraphicsResourceField, object>)declaration.Fields()).Clear());
        Assert.Throws<ObjectDisposedException>(() => pass.KeepAlive());
        snapshot.Dispose();
        using GraphicsPipelineTemplate first = declaration.Materialize();
        using GraphicsPipelineTemplate second = declaration.Materialize();
        first.CheckAdmission();
        first.Dispose();
        second.CheckAdmission();
        Assert.Equal("observe", Assert.Single(second.Passes).Symbol.Name);
        Assert.Same(input, Assert.Single(second.Textures));
    }
}
