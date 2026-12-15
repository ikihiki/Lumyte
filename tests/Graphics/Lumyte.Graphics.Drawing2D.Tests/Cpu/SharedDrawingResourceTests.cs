using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Xunit;
using Graph = Lumyte.Graphics.Pipelines.GraphicsPipelineBuilder;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks fixture-scoped pipeline reuse without sharing graph-local storage.</summary>
public sealed partial class SharedDrawingResourceTests
{
    /// <summary>Small composites use a separate bounded interpreter without shrinking the full path.</summary>
    [Fact]
    public void CompositePipelinesSelectCapacityAndRetainOwnership()
    {
        var device = new ProfilingDevice();
        using var resources = new DrawingPipelineResources2D(device);
        IGraphicsPipeline compact = resources.CompositePipeline(new DrawingInstruction[8]);
        Assert.Same(compact, resources.CompositePipeline(new DrawingInstruction[1]));
        Assert.Same(DrawingShaders2D.Get("drawing-small-fragment"), compact.Desc.FragmentShader!.Artifact);
        Assert.Same(resources.RootPipeline, resources.CompositePipeline(new DrawingInstruction[9]));
        Assert.Same(resources.RootPipeline, resources.CompositePipeline(new DrawingInstruction[256]));
        Assert.Same(resources.RootPipeline, resources.CompositePipeline([new() { Kind = 9 }]));
        Assert.Same(resources.RootPipeline, resources.CompositePipeline([]));
        Assert.Equal(0, device.DisposedPipelines);
        resources.Dispose();
        Assert.Equal(device.Pipelines.Count, device.DisposedPipelines);
    }

    /// <summary>Compact compilation preserves the full instruction and argument wire layouts.</summary>
    [Fact]
    public void CompactCompositeKeepsTheCanonicalWireLayout()
    {
        foreach (ShaderTarget target in Enum.GetValues<ShaderTarget>())
        {
            using var full = JsonDocument.Parse(DrawingShaders2D.Fragment.GetTarget(target).ReflectionJson);
            using var compact = JsonDocument.Parse(DrawingShaders2D.Get("drawing-small-fragment").GetTarget(target).ReflectionJson);
            foreach (string name in new[] { "__lumyte_schema_DrawingInstruction", "__lumyte_schema_DrawingArguments" })
            {
                string Layout(JsonDocument document) => document.RootElement.GetProperty("parameters").EnumerateArray()
                    .Single(parameter => parameter.GetProperty("name").GetString() == name).GetProperty("type").GetRawText();
                Assert.Equal(Layout(full), Layout(compact));
            }
        }
    }

    /// <summary>Concurrent preparations share only the validated, device-independent shader.</summary>
    [Fact]
    public void EmbeddedArtifactsShareValidationAndKeepExtractedCodePrivate()
    {
        var artifacts = new ShaderArtifact[8];
        Parallel.For(0, artifacts.Length, i => artifacts[i] = DrawingShaders2D.Get("rectangles-vertex"));
        Assert.All(artifacts, artifact => Assert.Same(artifacts[0], artifact));
        Assert.NotSame(artifacts[0], DrawingShaders2D.Get("rectangles-fragment"));
        byte[] code = artifacts[0].GetTarget(ShaderTarget.SpirV).Code;
        byte original = code[0];
        code[0] ^= 0xff;
        Assert.Equal(original, artifacts[1].GetTarget(ShaderTarget.SpirV).Code[0]);
    }

    /// <summary>Separate renders share fixed pipelines but return all private storage and ownership.</summary>
    /// <returns>The asynchronous preparations.</returns>
    [Fact]
    public async Task SerialGraphsReusePipelinesAndKeepPrivateStorageAsync()
    {
        var device = new ProfilingDevice();
        using var state = new DrawingResourceState2D(device, numericPoolBudget: 0);
        await PrepareAsync(device, state, new(1, 0, 0, 1));
        int first = device.Pipelines.Count;
        Assert.True(first >= 2);
        IGraphicsPipeline[] pipelines = [.. device.Pipelines];
        int buffers = device.NativeBuffers;
        await PrepareAsync(device, state, new(0, 0, 1, 1));
        Assert.Equal(first, device.Pipelines.Count);
        Assert.Equal(pipelines, device.Pipelines);
        Assert.True(device.NativeBuffers > buffers);
        Assert.Equal(0, state.IdleRecordBytes);
        Assert.Equal(0, device.DisposedPipelines);
        state.Dispose();
        Assert.Equal(first, device.DisposedPipelines);
        Assert.Throws<ObjectDisposedException>(() => state.Retain());
    }

    /// <summary>Foreign-device construction fails without acquiring a use or populating another cache.</summary>
    [Fact]
    public void ContextsCannotCrossDevicesAndClosedContextsCannotBeReopened()
    {
        var device = new ProfilingDevice();
        using var state = new DrawingResourceState2D(device);
        using var graph = new Graph(new ProfilingDevice());
        var description = new TextureDesc { Width = 1, Height = 1, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment };
        var canvas = new RenderGraphCanvas2D();
        canvas.Begin();
        RenderGraphDrawList2D list = canvas.End();
        var target = new RenderTargetBinding2D { Texture = graph.CreateTexture(description), Description = description };
        Assert.Throws<ArgumentException>(() => new RenderGraphRenderer2D(DrawingCommandRenderers2D.CreateDefault(), list, target, new(graph), state));
        Assert.Empty(device.Pipelines);
        state.Dispose();
        Assert.Throws<ObjectDisposedException>(() => state.Retain());
        using var sameDeviceGraph = new Graph(device);
        var sameDeviceTarget = new RenderTargetBinding2D { Texture = sameDeviceGraph.CreateTexture(description), Description = description };
        Assert.Throws<ObjectDisposedException>(() => new RenderGraphRenderer2D(DrawingCommandRenderers2D.CreateDefault(), list, sameDeviceTarget, new(sameDeviceGraph), state));
        Assert.Empty(device.Pipelines);
    }

    /// <summary>The root can close before prepared work; its last use retires pipelines exactly once.</summary>
    /// <returns>The asynchronous preparation.</returns>
    [Fact]
    public async Task ClosingRootDoesNotFreePreparedGraphResourcesAsync()
    {
        var device = new ProfilingDevice();
        using var state = new DrawingResourceState2D(device, numericPoolBudget: 0);
        using var graph = new Graph(device);
        using RenderGraphRenderer2D renderer = CreateRenderer(graph, state, new(1, 0, 0, 1));
        using PreparedDrawingPasses2D prepared = await graph.Append2D(renderer);
        renderer.Dispose();
        state.Dispose();
        Assert.Equal(0, device.DisposedPipelines);
        Assert.Throws<ObjectDisposedException>(() => state.Retain());
        prepared.Dispose();
        prepared.Dispose();
        Assert.Equal(device.Pipelines.Count, device.DisposedPipelines);
    }

    /// <summary>Default resources retain the fixed ABI identity; cloned external artifacts remain legacy.</summary>
    [Fact]
    public void DefaultAndReferenceCachesRemainDistinctAndDeviceBound()
    {
        var firstDevice = new ProfilingDevice();
        var secondDevice = new ProfilingDevice();
        using var first = new DrawingResourceState2D(firstDevice);
        using var second = new DrawingResourceState2D(secondDevice);
        Assert.NotSame(first.Resources.Pipeline, second.Resources.Pipeline);
        Assert.NotSame(first.Records(), second.Records());
        Assert.NotNull(first.Records());
        using IGraphicsShader vertex = firstDevice.CreateShader(new ShaderArtifact(DrawingShaders2D.Vertex.GetBinary()));
        using IGraphicsShader fragment = firstDevice.CreateShader(new ShaderArtifact(DrawingShaders2D.Fragment.GetBinary()));
        using IGraphicsPipeline pipeline = firstDevice.CreateGraphicsPipeline(new() { VertexShader = vertex, FragmentShader = fragment });
        using var reference = new DrawingResourceState2D(firstDevice, new(firstDevice, pipeline));
        Assert.Null(reference.Records());
        Assert.Null(reference.Rectangles());
        Assert.NotSame(first.Resources.Pipeline, reference.Resources.Pipeline);
    }
}
