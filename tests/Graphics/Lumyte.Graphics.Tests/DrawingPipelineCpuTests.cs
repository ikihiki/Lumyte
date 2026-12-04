using System.Reflection;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises actual builtin template lowering on the managed recording backend, without claiming pixel execution.</summary>
public sealed class DrawingPipelineCpuTests
{
    private static TextureDesc Target => new() { Width = 8, Height = 8, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };

    /// <summary>Checks native resources and execution owners are fresh for two uses of one immutable definition.</summary>
    /// <returns>The recording-only CPU regression.</returns>
    [Fact]
    public async Task TwoFramesHaveFreshOwnersAndNoSubmissionAsync()
    {
        using var device = new CpuGraphicsDevice();
        using DrawingPipelineTemplate2D template = CreateTemplate(device);
        AssertDetached(template, new HashSet<object>(ReferenceEqualityComparer.Instance));
        long previousShaders = 0;
        for (int frame = 0; frame < 2; frame++)
        {
            using (var resources = new DrawingPipelineResources2D(device))
            using (var graph = new GraphicsPipelineBuilder(device))
            {
                GraphicsPipelineTexture target = graph.CreateTexture(Target);
                graph.Invoke(template.Template, new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> { [template.Target] = target }, new GraphicsTemplateArguments().Set(template.Resources, resources));
                graph.MarkOutput(target);
                using CompiledGraphicsPipeline plan = graph.Compile();
                using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
                await plan.RecordAsync(commands);
                Assert.True(device.Counters.ShaderCreates > previousShaders);
                previousShaders = device.Counters.ShaderCreates;
                Assert.Equal(0, device.Counters.Submissions);
                commands.Dispose();
                plan.Dispose();
            }

            Assert.Equal(0, device.Counters.LiveResources);
        }
    }

    /// <summary>Checks final culling suppresses every builtin mapping, native shader preparation and temporary allocation.</summary>
    /// <returns>The recording-only CPU regression.</returns>
    [Fact]
    public async Task DeadDrawingDoesNotPrepareOrAllocateAsync()
    {
        using var device = new CpuGraphicsDevice();
        using DrawingPipelineTemplate2D template = CreateTemplate(device);
        using var resources = new DrawingPipelineResources2D(device);
        using var graph = new GraphicsPipelineBuilder(device);
        graph.Invoke(template.Template, new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> { [template.Target] = graph.CreateTexture(Target) }, new GraphicsTemplateArguments().Set(template.Resources, resources));
        using CompiledGraphicsPipeline plan = graph.Compile();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        await plan.RecordAsync(commands);
        Assert.Equal(0, plan.Statistics.LivePasses);
        Assert.Equal(0, device.Counters.ShaderCreates);
        Assert.Equal(0, device.Counters.BufferCreates);
        Assert.Equal(0, device.Counters.TextureCreates);
        commands.Dispose();
    }

    /// <summary>Checks partial native preparation failure retires all allocations and a fresh invocation can reuse the same definition.</summary>
    /// <returns>The recording-only CPU regression.</returns>
    [Fact]
    public async Task WrongDeviceFailureCleansUpAndFreshInvocationSucceedsAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var foreign = new CpuGraphicsDevice();
        using DrawingPipelineTemplate2D template = CreateTemplate(device);
        using (var resources = new DrawingPipelineResources2D(foreign))
        using (var graph = new GraphicsPipelineBuilder(device))
        {
            GraphicsPipelineTexture target = graph.CreateTexture(Target);
            graph.Invoke(template.Template, new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> { [template.Target] = target }, new GraphicsTemplateArguments().Set(template.Resources, resources));
            graph.MarkOutput(target);
            using CompiledGraphicsPipeline plan = graph.Compile();
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            await Assert.ThrowsAsync<ArgumentException>(async () => await plan.RecordAsync(commands));
            Assert.Equal(0, device.Counters.Draws);
            commands.Dispose();
            plan.Dispose();
        }

        Assert.Equal(0, device.Counters.LiveResources);
        using (var resources = new DrawingPipelineResources2D(device))
        using (var graph = new GraphicsPipelineBuilder(device))
        {
            GraphicsPipelineTexture target = graph.CreateTexture(Target);
            graph.Invoke(template.Template, new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> { [template.Target] = target }, new GraphicsTemplateArguments().Set(template.Resources, resources));
            graph.MarkOutput(target);
            using CompiledGraphicsPipeline plan = graph.Compile();
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            await plan.RecordAsync(commands);
            Assert.True(device.Counters.Draws > 0);
            commands.Dispose();
            plan.Dispose();
        }

        Assert.Equal(0, device.Counters.LiveResources);
        Assert.Equal(0, foreign.Counters.LiveResources);
    }

    /// <summary>Checks callback effects are rejected rather than captured or replayed by template mode.</summary>
    [Fact]
    public void ArbitraryCallbacksRemainExplicitLegacyOnly()
    {
        using var device = new CpuGraphicsDevice();
        var canvas = new RenderGraphCanvas2D();
        canvas.Begin();
        canvas.BeginLayer(new() { ContentBounds = new(0, 0, 8, 8), Effects = _ => throw new InvalidOperationException("must not run") });
        canvas.FillRect(new(0, 0, 8, 8), new SRgba<float>(1, 0, 0, 1));
        canvas.EndLayer();
        Assert.Throws<NotSupportedException>(() => DrawingPipelineTemplate2D.Compile(canvas.End(), new() { Description = Target, LoadOp = AttachmentLoadOp.Clear }, device.Caps));
        Assert.Equal(0, device.Counters.LiveResources);
    }

    private static DrawingPipelineTemplate2D CreateTemplate(CpuGraphicsDevice device)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 8, 8), new SRgba<float>(1, 0, 0, 0.5f));
        canvas.Save();
        canvas.ClipRect(new(1.5f, 0, 4, 8));
        canvas.FillCircle(new(4, 4), 20, PaintGraph2D.LinearGradient(new(0, 0), new(8, 0), [new(0, new(1, 0, 0, 1)), new(1, new(0, 0, 1, 1))]));
        canvas.Restore();
        var analysis = DrawingPipelineAnalysis2D.Analyze(canvas.End(), new() { Description = Target, LoadOp = AttachmentLoadOp.Clear }, device.Caps);
        return DrawingPipelineTemplate2D.Compile(analysis);
    }

    private static void AssertDetached(object? value, HashSet<object> seen)
    {
        if (value is null || value.GetType().IsPrimitive || value.GetType().IsEnum || value is string || !seen.Add(value))
        {
            return;
        }

        Assert.False(value is IGraphicDevice or IGraphicsTexture or IGraphicsTextureView or IGraphicsSampler or IGraphicsPipeline or GraphicsPipelineResource or DrawList2D or RenderGraphDrawList2D or GraphicsTemplatePreparationContext);
        if (value is Array array)
        {
            foreach (object? element in array)
            {
                AssertDetached(element, seen);
            }

            return;
        }

        for (Type? type = value.GetType(); type is not null; type = type.BaseType)
        {
            foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                AssertDetached(field.GetValue(value), seen);
            }
        }
    }
}
