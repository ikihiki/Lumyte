using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises the public effect-like drawing facade and its isolated retained ownership.</summary>
public sealed class DrawingFacadeTests
{
    /// <summary>Checks changed frames, real selected components, blur interoperability and cleanup retry.</summary>
    /// <returns>The completed facade lifecycle checks.</returns>
    [Fact]
    public async Task EffectLikeDrawingRetainsLogicalResourcesAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = Description();
        using IGraphicsTexture destination = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D first = new StandardDrawingPipelineBuilder2D().Build(session);
        int selected = 0;
        using DrawingRenderer2D second = new DrawingPipelineBuilder2D().SelectCommand(command => command is DrawEffectImageCommand2D, (builder, input) =>
        {
            selected++;
            return DrawingPipelineBuilder2D.Standard(builder, input);
        }).Build(session);
        var lifetime = new Lifetime();
        var definition = new Facade(first, second, description, resources, lifetime);
        var target = new DrawingTarget2D { Description = description, Image = new(destination, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        long buffers = 0, textures = 0, pipelines = 0;
        for (int frame = 0; frame < 6; frame++)
        {
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            await session.RecordAsync(definition, (Commands(frame), target), commands);
            Assert.NotNull(definition.Image);
            Assert.True(definition.Image.Value.Texture.IsTransient);
            Assert.Equal(EffectColorSemantic.DisplayLinear, definition.Image.Value.ColorSemantic);
            if (frame == 0)
            {
                (buffers, textures, pipelines) = (device.Counters.BufferCreates, device.Counters.TextureCreates, device.Counters.PipelineCreates);
            }
            else
            {
                Assert.Equal(buffers, device.Counters.BufferCreates);
                Assert.Equal(textures, device.Counters.TextureCreates);
                Assert.Equal(pipelines, device.Counters.PipelineCreates);
            }
        }

        Assert.Equal(6, selected);
        long live = device.Counters.LiveResources;
        lifetime.Failures = 1;
        int before = lifetime.Attempts;
        Assert.Throws<InvalidOperationException>(first.Dispose);
        first.Dispose();
        first.Dispose();
        Assert.Equal(before + 2, lifetime.Attempts);
        Assert.True(device.Counters.LiveResources < live);
        long afterFirst = device.Counters.LiveResources;
        second.Dispose();
        Assert.True(device.Counters.LiveResources < afterFirst);
        await session.ResetAsync();
    }

    /// <summary>Rejects foreign logical resources, mismatched semantics, aliases and closed owners without declarations or allocations.</summary>
    /// <returns>The completed admission checks.</returns>
    [Fact]
    public async Task InvalidFacadeAdmissionDoesNotMutateGraphAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = Description();
        using IGraphicsTexture destination = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        await using var other = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using GraphicsPipelineBuilder graph = session.CreateBuilder();
        using GraphicsPipelineBuilder foreign = other.CreateBuilder();
        DrawList2D commands = Commands(0);
        long allocations = device.Counters.LiveResources;
        int declarations = graph.NextSessionDeclaration();
        Assert.Throws<ArgumentException>(() => graph.AppendDrawing(renderer, commands, description with { Format = TextureFormat.Rgba8Srgb }, resources));
        Assert.Throws<InvalidOperationException>(() => foreign.AppendDrawing(renderer, commands, description, resources));
        Assert.Equal(declarations + 1, graph.NextSessionDeclaration());
        Assert.Equal(allocations, device.Counters.LiveResources);
        using (GraphicsPipelineBuilder closed = session.CreateBuilder())
        {
            closed.Dispose();
            Assert.Throws<ObjectDisposedException>(() => closed.AppendDrawing(renderer, commands, description, resources));
        }

        EffectImage image = graph.AppendDrawing(renderer, commands, description, resources);
        Assert.Equal(allocations, device.Counters.LiveResources);
        var target = new DrawingTarget2D { Description = description, Image = new(destination, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        int checkpoint = foreign.NextSessionDeclaration();
        using DrawingRenderer2D foreignRenderer = new StandardDrawingPipelineBuilder2D().Build(other);
        Assert.Throws<ArgumentException>(() => foreign.AppendDrawing(foreignRenderer, image, target, resources));
        Assert.Equal(checkpoint + 1, foreign.NextSessionDeclaration());
        Assert.Throws<ArgumentException>(() => graph.AppendDrawing(renderer, image with { ColorSemantic = EffectColorSemantic.SceneLinear }, target, resources));
        Assert.Throws<ArgumentException>(() => graph.AppendDrawing(renderer, image with { Bounds = new(0, 0, 1, 1) }, target, resources));
        Assert.Throws<ArgumentException>(() => graph.AppendDrawing(renderer, image, target with { Image = new(image.Texture) }, resources));
        renderer.Dispose();
        int current = graph.NextSessionDeclaration();
        Assert.Throws<ObjectDisposedException>(() => graph.AppendDrawing(renderer, commands, description, resources));
        Assert.Equal(current + 1, graph.NextSessionDeclaration());
        await session.DisposeAsync();
        Assert.Throws<ObjectDisposedException>(() => graph.AppendDrawing(renderer, commands, description, resources));
    }

    /// <summary>Checks ordinary session-associated one-shot plans do not allocate during declaration and execute the same facade.</summary>
    /// <returns>The completed transient checks.</returns>
    [Fact]
    public async Task TransientFacadeSharesLogicalEdgesAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = Description();
        using IGraphicsTexture destination = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D first = new StandardDrawingPipelineBuilder2D().Build(session);
        using DrawingRenderer2D second = new StandardDrawingPipelineBuilder2D().Build(session);
        using GraphicsPipelineBuilder graph = session.CreateBuilder();
        long allocations = device.Counters.LiveResources;
        EffectImage a = graph.AppendDrawing(first, Commands(0), description, resources);
        EffectImage b = graph.AppendGaussianBlur(a, 3, 3);
        Assert.Equal(allocations, device.Counters.LiveResources);
        Assert.True(b.Bounds.Width > a.Bounds.Width);
        EffectImage output = graph.AppendDrawing(second, b, new() { Description = description, Image = new(destination, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear }, resources);
        Assert.Same(destination, output.Texture.Allocation);
        using CompiledGraphicsPipeline compiled = graph.Compile();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        await compiled.RecordAsync(commands);
        commands.Dispose();
        Assert.True(device.Counters.Draws > 0);
    }

    /// <summary>Unconsumed logical drawing is culled and allocates no native resources.</summary>
    /// <returns>The completed culling check.</returns>
    [Fact]
    public async Task UnconsumedDrawingImageIsCulledAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using GraphicsPipelineBuilder graph = session.CreateBuilder();
        long allocations = device.Counters.LiveResources;
        graph.AppendDrawing(renderer, Commands(0), Description(), resources);
        using CompiledGraphicsPipeline compiled = graph.Compile();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        long commandAllocation = device.Counters.LiveResources;
        await compiled.RecordAsync(commands);
        Assert.Empty(compiled.PassNames);
        Assert.Equal(commandAllocation, device.Counters.LiveResources);
        Assert.True(allocations <= commandAllocation);
        commands.Dispose();
    }

    /// <summary>Checks the layered overload remains ordinary logical drawing rather than a separate execution.</summary>
    /// <returns>The completed layered facade check.</returns>
    [Fact]
    public async Task LayeredFacadeDeclaresOrdinaryComponentsAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = Description();
        using IGraphicsTexture destination = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D first = new StandardDrawingPipelineBuilder2D().Build(session);
        using DrawingRenderer2D second = new StandardDrawingPipelineBuilder2D().Build(session);
        using GraphicsPipelineBuilder graph = session.CreateBuilder();
        var canvas = new RenderGraphCanvas2D();
        canvas.Begin();
        canvas.BeginLayer(new() { ContentBounds = new(0, 0, 8, 8) });
        canvas.FillRect(new(0, 0, 8, 8), new SRgba<float>(1, 0, 0, 1));
        canvas.EndLayer();
        long native = device.Counters.LiveResources;
        EffectImage source = graph.AppendDrawing(first, canvas.End(), description, resources);
        graph.AppendDrawing(second, source, new() { Description = description, Image = new(destination, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear }, resources);
        Assert.Equal(native, device.Counters.LiveResources);
        using CompiledGraphicsPipeline compiled = graph.Compile();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        await compiled.RecordAsync(commands);
        Assert.Contains(compiled.PassNames, name => name.Contains("initialize-target", StringComparison.Ordinal));
        commands.Dispose();
    }

    private static TextureDesc Description() => new() { Width = 8, Height = 8, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };

    private static DrawList2D Commands(int frame)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(frame % 2, 0, 6, 8), new SRgba<float>(1, 0, 0, 1));
        return canvas.End();
    }

    private sealed class Facade(DrawingRenderer2D first, DrawingRenderer2D second, TextureDesc description, DrawingPipelineResources2D resources, Lifetime lifetime) : IGraphicsPipelineDefinition<(DrawList2D Commands, DrawingTarget2D Target)>
    {
        internal EffectImage? Image { get; private set; }

        public void AppendTo(GraphicsPipelineBuilder builder, (DrawList2D Commands, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
        {
            EffectImage a = builder.AppendDrawing(first, input.Commands, description, resources, cancellationToken: cancellationToken);
            EffectImage b = builder.AppendGaussianBlur(a, 3, 3);
            Image = a;
            builder.AppendDrawing(second, builder.AppendOpacity(b, 0.5f), input.Target, resources, cancellationToken: cancellationToken);
            builder.Retain(lifetime);
        }
    }

    private sealed class Lifetime : IGraphicsPipelineLifetime
    {
        internal int Failures { get; set; }

        internal int Attempts { get; private set; }

        public void Validate()
        {
        }

        public void Dispose()
        {
            Attempts++;
            if (Failures-- > 0)
            {
                throw new InvalidOperationException("injected cleanup");
            }
        }
    }
}
