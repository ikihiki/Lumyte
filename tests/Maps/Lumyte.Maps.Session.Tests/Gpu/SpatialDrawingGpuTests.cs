using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Real-device comparisons for independent local preparation, current-coordinate sampling and tiled output.</summary>
public sealed partial class SpatialDrawingGpuTests
{
    /// <summary>Tiles preserve holes, self intersections, gradients, clips, alpha and view changes on both Windows backends.</summary>
    /// <returns>The reference pixel comparisons.</returns>
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task TiledViewsMatchWholeTargetAsync()
    {
        foreach (bool direct in new[] { false, true })
        {
            if (direct && !OperatingSystem.IsWindows())
            {
                continue;
            }

            using IDisposable owner = direct ? Direct3D12Device.Create() : WgpuDevice.Create();
            var device = (IGraphicDevice)owner;
            DrawList2D content = Content(true);
            using var scene = new DrawingScene2D();
            scene.Insert(scene.Root, 0, content);
            DrawingNodeId2D second = scene.Insert(scene.Root, 1, content);
            scene.SetTransform(second, Matrix3x2.CreateTranslation(47.375f, 23.125f));
            using DrawingSnapshot2D snapshot = scene.CaptureSnapshot();
            using var baseline = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
            foreach (int edge in new[] { 32, 64, 128 })
            {
                using var tiled = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault()) { Tiling = new() { TileSizePixels = edge } };
                using DrawingPreparationTicket2D request = tiled.RequestPreparation(content, new());
                Assert.Equal((await RenderAsync(device, baseline, snapshot, new(), false)).Pixels, (await RenderAsync(device, tiled, snapshot, new(), false)).Pixels);
                foreach (Matrix3x2 view in new[] { Matrix3x2.Identity, Matrix3x2.CreateTranslation(3.125f, -1.375f), Matrix3x2.CreateScale(1.17f, .91f) * Matrix3x2.CreateRotation(.13f) })
                {
                    var options = new DrawingFrameOptions2D { ViewTransform = view };
                    Result expected = await RenderAsync(device, baseline, snapshot, options);
                    Result actual = await RenderAsync(device, tiled, snapshot, options);
                    Assert.Equal(expected.Pixels, actual.Pixels);
                    Assert.True(actual.Tiles.References > 0);
                    Assert.Equal(actual.Tiles.TotalTiles, actual.Tiles.CompleteTiles);
                    Assert.Equal(1, actual.Progress.ReadyGroups);
                    Assert.Equal(1, request.Progress.Builds);
                }
            }
        }
    }

    /// <summary>Upload chunks survive aborted commands, converge within a byte budget and draw no uninitialized content.</summary>
    /// <returns>The partial-upload and completion checks.</returns>
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task ProgressiveUploadsConvergeAfterAbortAsync()
    {
        using IDisposable owner = OperatingSystem.IsWindows() ? Direct3D12Device.Create() : WgpuDevice.Create();
        var device = (IGraphicDevice)owner;
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault()) { Tiling = new() { TileSizePixels = 32 } };
        using var scene = new DrawingScene2D();
        var tiny = new Canvas2D();
        tiny.Begin();
        var line = new PathBuilder2D();
        line.MoveTo(new(10, 10));
        line.CubicTo(new(10, 100), new(130, -30), new(140, 100));
        tiny.StrokePath(line.Build(), new SRgba<float>(1, .5f, 0, .6f), new() { Width = 3, Join = LineJoin2D.Round });
        DrawList2D content = tiny.End();
        scene.Insert(scene.Root, 0, content);
        using DrawingSnapshot2D snapshot = scene.CaptureSnapshot();
        using DrawingPreparationTicket2D request = renderer.RequestPreparation(content, new());
        while (request.Progress.ReadyGroups == 0)
        {
            await renderer.AdvancePreparationAsync(1);
        }

        var options = new DrawingFrameOptions2D { Availability = DrawingFrameAvailability2D.Progressive, MaximumUploadBytes = 4096 };
        using (IGraphicsTexture texture = device.CreateTexture(Description()))
        using (IGraphicsTextureView view = texture.CreateView())
        using (PreparedDrawingFrame2D frame = await renderer.PrepareAsync(snapshot, new() { View = view, LoadOp = AttachmentLoadOp.Clear, PixelScale = 1.25f }, options))
        {
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            frame.Record(commands);
            commands.Dispose();
            frame.AbortUnsubmitted();
        }

        Result paused = await RenderAsync(device, renderer, snapshot, options with { MaximumUploadBytes = 0 });
        Assert.True(paused.Progress.PendingGroups > 0);
        Assert.True(paused.Tiles.IncompleteTiles > 0);
        Assert.All(paused.Pixels, value => Assert.Equal(0, value));
        int partial = 0;
        Result actual = paused;
        for (int index = 0; index < 1000 && actual.Progress.PendingGroups != 0; index++)
        {
            actual = await RenderAsync(device, renderer, snapshot, options);
            partial += actual.Progress.PendingGroups > 0 ? 1 : 0;
        }

        Assert.True(partial > 0);
        Assert.True(actual.Progress.PendingGroups == 0, $"Remaining copies: {actual.Progress.PendingUploadBytes}, retention: {renderer.RetentionStatistics}");
        using var baseline = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
        Assert.Equal((await RenderAsync(device, baseline, snapshot, new())).Pixels, actual.Pixels);
        Result resident = await RenderAsync(device, renderer, snapshot, options with { MaximumUploadBytes = 0 });
        Assert.Equal(actual.Pixels, resident.Pixels);
        Assert.Equal(0, resident.Progress.PendingGroups);
    }

    /// <summary>Offscreen preparation remains usable after a large move and shares confirmed immutable GPU payloads.</summary>
    /// <returns>The current-transform and reuse comparisons.</returns>
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task MovingInstancesReuseLocalAndGpuPayloadsAsync()
    {
        using IDisposable owner = OperatingSystem.IsWindows() ? Direct3D12Device.Create() : WgpuDevice.Create();
        var device = (IGraphicDevice)owner;
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault()) { Tiling = new() { TileSizePixels = 64 } };
        using var baseline = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
        using var scene = new DrawingScene2D();
        DrawList2D content = Content(false);
        DrawingNodeId2D node = scene.Insert(scene.Root, 0, content);
        using DrawingPreparationTicket2D request = renderer.RequestPreparation(content, new());
        scene.SetTransform(node, Matrix3x2.CreateTranslation(-5000, -5000));
        using (DrawingSnapshot2D offscreen = scene.CaptureSnapshot())
        {
            await RenderAsync(device, renderer, offscreen, new());
        }

        scene.SetTransform(node, Matrix3x2.Identity);
        using DrawingSnapshot2D snapshot = scene.CaptureSnapshot();
        Result initial = await RenderAsync(device, renderer, snapshot, new());
        Assert.Equal((await RenderAsync(device, baseline, snapshot, new())).Pixels, initial.Pixels);
        long before = renderer.SharedNumericPayloadHits;
        var moved = new DrawingFrameOptions2D { ViewTransform = Matrix3x2.CreateTranslation(4.125f, 3.375f) };
        Result actual = await RenderAsync(device, renderer, snapshot, moved);
        Assert.Equal((await RenderAsync(device, baseline, snapshot, moved)).Pixels, actual.Pixels);
        Assert.True(renderer.SharedNumericPayloadHits > before);
        Assert.True(renderer.ReusedNumericUploadBytes > 0);
        Assert.Equal(1, request.Progress.Builds);
    }
}
