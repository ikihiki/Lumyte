using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks the real map adapter through the shared retained graphics session.</summary>
public sealed partial class MapRecordingTests
{
    /// <summary>Camera translation changes placement without retransferring retained tile geometry.</summary>
    /// <returns>The completed upload-counter checks.</returns>
    /// <param name="scanline">The interchangeable raster component policy.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SceneSessionPanDoesNotUploadGeometryAsync(bool scanline)
    {
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("scene-upload", new Source(), [new Stage(false)], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(1, 2), Style(false), new() { MaxRetainedDrawingCpuBytes = 0 }, [new(1, 0, 0)]);
        map.SetViewport(new(128, 128));
        map.SetCamera(new(-90, 66.51326044311186, 1));
        await AdoptCountAsync(map, 1);
        using var drawing = new MapDrawingScene2D(map);
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = new() { Width = 128, Height = 128, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment };
        using IGraphicsTexture texture = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D().Use(scanline ? DrawingPipelineComponents2D.GpuScanline : DrawingPipelineComponents2D.Standard).Build(session);
        var definition = new SceneTestPipeline(renderer, resources);
        var target = new DrawingTarget2D { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        await UpdateSceneAsync(drawing);
        using (DrawingSceneReadLease2D read = drawing.Scene.Borrow())
        {
            await session.ExecuteAsync(definition, (read, target));
        }

        map.Pan(new(8, 4));
        await UpdateSceneAsync(drawing);
        device.ResetCounters();
        using (DrawingSceneReadLease2D read = drawing.Scene.Borrow())
        {
            await session.ExecuteAsync(definition, (read, target));
        }

        Assert.Equal(0, device.Counters.UploadedBytes);
        Assert.Equal(0, device.Counters.Copies);
        Assert.Equal(1, drawing.ContentBuilds);

        map.Pan(new(1024, 0));
        await UpdateSceneAsync(drawing);
        using (DrawingSceneReadLease2D read = drawing.Scene.Borrow())
        {
            await session.ExecuteAsync(definition, (read, target));
        }

        map.Pan(new(-1024, 0));
        await UpdateSceneAsync(drawing);
        device.ResetCounters();
        using (DrawingSceneReadLease2D read = drawing.Scene.Borrow())
        {
            await session.ExecuteAsync(definition, (read, target));
        }

        Assert.Equal(0, device.Counters.UploadedBytes);
        Assert.Equal(0, device.Counters.Copies);
        Assert.Equal(1, drawing.ContentBuilds);
    }

    /// <summary>Immediate DrawList input selects scanline compute through the same renderer/session facade.</summary>
    /// <returns>The completed command-counter checks.</returns>
    [Fact]
    public async Task ImmediateScanlineUsesCommonRendererAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = new() { Width = 32, Height = 32, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment };
        using IGraphicsTexture texture = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.GpuScanline).Build(session);
        var path = new PathBuilder2D();
        path.MoveTo(new(2, 2));
        path.LineTo(new(24, 2));
        path.LineTo(new(24, 24));
        path.Close();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillPath(path.Build(), new Lumyte.Mathematics.Colors.SRgba<float>(1, 0, 0, 1));
        var target = new DrawingTarget2D { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        await session.ExecuteAsync(renderer, new DrawingRecording2D(canvas.End(), target, resources));
        Assert.True(device.Counters.Dispatches > 0);
        Assert.Equal(1, device.Counters.Submissions);
    }

    private sealed class SceneTestPipeline(DrawingRenderer2D renderer, DrawingPipelineResources2D resources) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
            => renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
    }
}
