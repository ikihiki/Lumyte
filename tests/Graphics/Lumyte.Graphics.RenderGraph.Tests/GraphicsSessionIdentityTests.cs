using System.Reflection;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks declaration identity independently of imported-resource deduplication.</summary>
public sealed class GraphicsSessionIdentityTests
{
    private static TextureDesc Description => new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination };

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

    private static object NewAssets() => Activator.CreateInstance(typeof(GraphicsPipelineBuilder).Assembly.GetType("Lumyte.Graphics.Pipelines.GraphicsSessionAssets")!, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, [long.MaxValue, null, null], null)!;

    private static IDisposable Acquire(object assets, GraphicsPipelineBuilder builder, GraphicsPipelineResource resource, TestDevice device)
    {
        object key = Call(builder, "SessionResourceKey", resource);
        Func<IDisposable> create = () => (IDisposable)Call(resource, "Create", device);
        return (IDisposable)assets.GetType().GetMethod("Acquire", BindingFlags.Instance | BindingFlags.NonPublic)!.MakeGenericMethod(typeof(IDisposable)).Invoke(assets, [key, 0L, create, false])!;
    }

    private static void Set(object target, string name, object value) => target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);

    private static object Call(object target, string name, params object?[] arguments) => target.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Single(method => method.Name == name && !method.IsGenericMethod && method.GetParameters().Length == arguments.Length && method.GetParameters().Select((parameter, index) => arguments[index] is null || parameter.ParameterType.IsInstanceOfType(arguments[index])).All(matches => matches)).Invoke(target, arguments)!;
}
