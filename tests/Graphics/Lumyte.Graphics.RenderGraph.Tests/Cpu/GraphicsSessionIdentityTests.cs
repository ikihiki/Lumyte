using System.Reflection;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks declaration identity independently of imported-resource deduplication.</summary>
public sealed partial class GraphicsSessionIdentityTests
{
    /// <summary>Checks 1-2-1 imported allocations cannot move transient texture or storage sites.</summary>
    [Fact]
    public void AliasInputCountsPreserveNativeDeclarationIdentities()
    {
        var author = new GraphicsPipelineTemplateBuilder();
        var inputA = (GraphicsTemplateTexture)Call(author, "InputTexture", Description, "input-a");
        var inputB = (GraphicsTemplateTexture)Call(author, "InputTexture", Description, "input-b");
        var image = (GraphicsTemplateTexture)Call(author, "CreateTexture", Description, "image");
        MethodInfo bufferMethod = typeof(GraphicsPipelineTemplateBuilder).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic).Single(method => method.Name == "CreateBuffer");
        object storage = bufferMethod.MakeGenericMethod(typeof(int)).Invoke(author, [new BufferDesc<int> { Count = 4, Usage = BufferUsage.CopyDestination }, "storage"])!;
        using var template = (GraphicsPipelineTemplate)Call(author, "Compile");
        object assets = NewAssets();
        var device = new TestDevice();
        object definition = new();
        var runs = new List<IDisposable[]>();
        try
        {
            foreach (int count in new[] { 1, 2, 1 })
            {
                using var builder = new GraphicsPipelineBuilder(device);
                Set(builder, "SessionDefinition", definition);
                Set(builder, "SessionAssets", assets);
                var imports = new List<IGraphicsTexture>();
                var bindings = new List<GraphicsPipelineTexture>();
                for (int i = 0; i < count; i++)
                {
                    IGraphicsTexture imported = device.CreateTexture(Description);
                    imports.Add(imported);
                    bindings.Add(builder.ImportTexture(imported, TextureState.Undefined, default));
                }

                var inputs = new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> { [inputA] = bindings[0], [inputB] = bindings[^1] };
                object first = Call(builder, "Invoke", template, inputs, null);
                object second = Call(builder, "Invoke", template, inputs, null);
                var firstTexture = (GraphicsPipelineResource)Call(first, "Texture", image);
                var secondTexture = (GraphicsPipelineResource)Call(second, "Texture", image);
                var firstStorage = (GraphicsPipelineResource)Call(first, "Storage", storage);
                runs.Add([Acquire(assets, builder, firstTexture, device), Acquire(assets, builder, secondTexture, device), Acquire(assets, builder, firstStorage, device)]);
                foreach (IGraphicsTexture imported in imports)
                {
                    imported.Dispose();
                }
            }

            for (int i = 0; i < 3; i++)
            {
                Assert.Same(runs[0][i], runs[1][i]);
                Assert.Same(runs[0][i], runs[2][i]);
            }

            Assert.NotSame(runs[0][0], runs[0][1]);
            Assert.Equal(6, device.Textures); // Four imports plus two retained transient textures.
            Assert.Equal(1, device.Buffers);
        }
        finally
        {
            Call(assets, "Release");
        }
    }

    /// <summary>Checks reordered distinct descriptors never exchange samplers and equal descriptors reuse them.</summary>
    [Fact]
    public void SamplerDescriptorsSurviveResourceIndexRemapping()
    {
        object assets = NewAssets();
        object definition = new();
        var device = new TestDevice();
        SamplerDesc linear = new();
        SamplerDesc nearest = new() { MinFilter = FilterMode.Nearest };
        var runs = new List<IDisposable[]>();
        try
        {
            foreach (bool reverse in new[] { false, true, false })
            {
                using var builder = new GraphicsPipelineBuilder(device);
                Set(builder, "SessionDefinition", definition);
                Set(builder, "SessionAssets", assets);
                var first = (GraphicsPipelineResource)Call(builder, "GetSamplerResource", reverse ? nearest : linear);
                Call(builder, "CreateTexture", Description, "intervening");
                var second = (GraphicsPipelineResource)Call(builder, "GetSamplerResource", reverse ? linear : nearest);
                var equal = (GraphicsPipelineResource)Call(builder, "GetSamplerResource", new SamplerDesc());
                Assert.Same(reverse ? second : first, equal);
                IDisposable a = Acquire(assets, builder, first, device);
                IDisposable b = Acquire(assets, builder, second, device);
                runs.Add(reverse ? [b, a] : [a, b]);
            }

            Assert.NotSame(runs[0][0], runs[0][1]);
            Assert.Equal(linear, ((IGraphicsSampler)runs[0][0]).Desc);
            Assert.Equal(nearest, ((IGraphicsSampler)runs[0][1]).Desc);
            Assert.Same(runs[0][0], runs[1][0]);
            Assert.Same(runs[0][1], runs[1][1]);
            Assert.Same(runs[0][0], runs[2][0]);
            Assert.Same(runs[0][1], runs[2][1]);
        }
        finally
        {
            Call(assets, "Release");
        }
    }
}
