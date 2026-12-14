using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks preparation submitted over multiple frames.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Checks painter order and preservation of earlier pixels across submitted ranges.</summary>
    /// <returns>The real-device readback comparison.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task SampleableSlicesMatchWholeSceneAsync()
    {
        using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = new() { Width = 48, Height = 32, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled | TextureUsage.CopySource };
        using IGraphicsTexture whole = device.CreateTexture(description);
        using IGraphicsTexture sliced = device.CreateTexture(description);
        using IGraphicsTexture presented = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.GpuScanline).Build(session);
        using var compositor = new DrawingImageCompositor2D(device);
        using var scene = new DrawingScene2D();
        var path = new PathBuilder2D();
        path.MoveTo(new(2, 2));
        path.LineTo(new(42, 2));
        path.LineTo(new(42, 29));
        path.LineTo(new(2, 29));
        path.Close();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillPath(path.Build(), new SRgba<float>(1, 0, 0, 1));
        scene.Insert(scene.Root, 0, canvas.End());
        canvas.Begin();
        canvas.FillRect(new(12, 10, 40, 35), new SRgba<float>(0, 0.8f, 1, 0.5f));
        scene.Insert(scene.Root, 1, canvas.End());

        byte[] expected = await RenderAsync(device, session, renderer, resources, scene, whole, description);
        using DrawingSceneReadLease2D lease = scene.Borrow();
        var definition = new SliceDefinition(renderer, resources);
        var target = new DrawingTarget2D { Description = description, Image = new(sliced, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        await session.ExecuteAsync(definition, (lease, target, 0..1));
        target = target with { Image = new(sliced, TextureState.Sampled, new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead)), LoadOp = AttachmentLoadOp.Load };
        await session.ExecuteAsync(definition, (lease, target, 1..2));

        var output = new DrawingTarget2D { Description = description, Image = new(presented, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        await session.ExecuteAsync(new CompositeDefinition(compositor), (sliced, output));
        byte[] actual = await PixelsAsync(device, sliced, TextureState.Sampled);
        Assert.Equal(expected, actual);
        byte[] composited = await PixelsAsync(device, presented);
        Assert.Equal(new byte[] { 0, 0, 0, 0 }, composited.Skip(((12 * 48) + 7) * 4).Take(4));
        Assert.Equal(actual.Skip(((10 * 48) + 8) * 4).Take(4), composited.Skip(((12 * 48) + 12) * 4).Take(4));
    }

    /// <summary>Compares two tile submissions to an untiled render when translucent content crosses the seam.</summary>
    /// <returns>The real-device readback comparison.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task VirtualTilesPreservePainterOrderAtBoundariesAsync()
    {
        using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc desc = new() { Width = 48, Height = 32, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled | TextureUsage.CopySource | TextureUsage.CopyDestination };
        using IGraphicsTexture expectedTexture = device.CreateTexture(desc);
        using IGraphicsTexture result = device.CreateTexture(desc);
        using IGraphicsTexture scratch = device.CreateTexture(desc);
        using IGraphicsTexture partial = device.CreateTexture(desc);
        using var compositor = new DrawingImageCompositor2D(device);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.GpuScanline).Build(session);
        using var scene = new DrawingScene2D();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 48, 32), new SRgba<float>(0, 0, 1, 1));
        DrawingNodeId2D background = scene.Insert(scene.Root, 0, canvas.End());
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 1, new(0, 0, 48, 32));
        var path = new PathBuilder2D();
        path.MoveTo(new(2, 3));
        path.LineTo(new(43, 3));
        path.LineTo(new(37, 28));
        path.LineTo(new(5, 27));
        path.Close();
        canvas.Begin();
        canvas.FillPath(path.Build(), new SRgba<float>(0, 1, 0, 0.8f));
        DrawingNodeId2D geometry = viewport.Insert(0, canvas.End(), new(0, 0, 48, 32));
        canvas.Begin();
        canvas.FillRect(new(14, 8, 24, 14), new SRgba<float>(1, 0, 0, 0.5f));
        DrawingNodeId2D overlay = viewport.Insert(1, canvas.End(), new(14, 8, 24, 14));
        byte[] expected = await RenderAsync(device, session, renderer, resources, scene, expectedTexture, desc);

        using DrawingSceneReadLease2D lease = scene.Borrow();
        var tile = new DrawingTarget2D { Description = desc, Image = new(scratch, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        var destination = new DrawingTarget2D { Description = desc, Image = new(result, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        var nodes = new HashSet<DrawingNodeId2D> { background, geometry, overlay };
        var definition = new TileDefinition(renderer, resources);
        await session.ExecuteAsync(definition, (lease, tile, destination, new ScissorRect(0, 0, 24, 32), nodes));
        var preview = new DrawingTarget2D { Description = desc, Image = new(partial, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear, ClearColor = new(1, 0, 0, 1) };
        await session.ExecuteAsync(new PartialCompositeDefinition(compositor), (result, preview));
        byte[] inProgress = await PixelsAsync(device, partial);
        Assert.Equal(expected.Skip(((10 * 48) + 20) * 4).Take(4), inProgress.Skip(((10 * 48) + 20) * 4).Take(4));
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, inProgress.Skip(((10 * 48) + 28) * 4).Take(4));
        tile = tile with { Image = new(scratch, TextureState.CopySource, new(PipelineStage.Copy, ResourceAccess.CopyRead)), PixelOrigin = new(24, 0) };
        destination = destination with { Image = new(result, TextureState.Sampled, new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead)), LoadOp = AttachmentLoadOp.Load };
        await session.ExecuteAsync(definition, (lease, tile, destination, new ScissorRect(24, 0, 24, 32), nodes));
        byte[] tiled = await PixelsAsync(device, result, TextureState.Sampled);
        Assert.Equal(expected, tiled);
    }

    private sealed class PartialCompositeDefinition(DrawingImageCompositor2D compositor) : IGraphicsPipelineDefinition<(IGraphicsTexture Image, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (IGraphicsTexture Image, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
        {
            Rect2D extent = new(0, 0, 48, 32);
            compositor.AppendTo(builder, input.Image, input.Target, extent, new(50, 50, 1, 1));
            compositor.AppendCompletedRegions(builder, input.Image, input.Target with { LoadOp = AttachmentLoadOp.Load }, new ScissorRect[] { new(0, 0, 24, 32) });
        }
    }

    private sealed class TileDefinition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources)
        : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Lease, DrawingTarget2D Tile, DrawingTarget2D Destination, ScissorRect Region, HashSet<DrawingNodeId2D> Nodes)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Lease, DrawingTarget2D Tile, DrawingTarget2D Destination, ScissorRect Region, HashSet<DrawingNodeId2D> Nodes) input, CancellationToken cancellationToken = default)
            => renderer.AppendTile(builder, input.Lease, input.Tile, input.Destination, input.Region, input.Nodes, resources, cancellationToken);
    }

    private sealed class SliceDefinition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Lease, DrawingTarget2D Target, Range Entries)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Lease, DrawingTarget2D Target, Range Entries) input, CancellationToken cancellationToken = default)
            => renderer.AppendSampleable(builder, input.Lease, input.Target, resources, input.Entries, cancellationToken);
    }

    private sealed class CompositeDefinition(DrawingImageCompositor2D compositor) : IGraphicsPipelineDefinition<(IGraphicsTexture Image, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (IGraphicsTexture Image, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
            => compositor.AppendTo(builder, input.Image, input.Target, new(4, 2, 48, 32), new(8, 5, 40, 27));
    }
}
