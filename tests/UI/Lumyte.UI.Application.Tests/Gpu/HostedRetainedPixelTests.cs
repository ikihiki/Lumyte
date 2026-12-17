using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Tests;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Charts;
using Lumyte.UI.Windowing;
using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks retained hosted placements against independently recorded direct GPU pixels.</summary>
public sealed partial class HostedRetainedPixelTests
{
    /// <summary>Checks a mid-scene image, an intervening draw, a second clipped image and a final overlay in one execution.</summary>
    /// <returns>The device-pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [IntegrationGpuFact]
    public async Task WgpuImageLayersRespectHostClipsAndOrdinaryOverlaysAsync()
    {
        using var device = WgpuDevice.Create();
        using var presenter = new UiHostPresenter(device, default);
        var canvas = new Canvas2D();
        var bounds = new Rect2D(0, 0, 64, 48);
        var red = new SRgba<float>(1, 0, 0, 1);
        var green = new SRgba<float>(0, 1, 0, 1);
        var blue = new SRgba<float>(0, 0, 1, 1);
        using UiVisualSnapshot? first = await presenter.CaptureVisualAsync(Rect(bounds, blue), 64, 48, new Reservation());
        using UiVisualSnapshot? second = await presenter.CaptureVisualAsync(Rect(bounds, green), 64, 48, new Reservation());
        Assert.NotNull(first);
        Assert.NotNull(second);
        using var scene = new DrawingScene2D();
        scene.Insert(scene.Root, 0, Rect(bounds, red));
        scene.Insert(scene.Root, 1, Rect(new(12, 0, 6, 48), red));
        scene.Insert(scene.Root, 2, Rect(new(0, 20, 64, 5), blue));
        using DrawingSnapshot2D snapshot = scene.CaptureSnapshot();
        using IGraphicsTexture target = device.CreateTexture(new() { Width = 64, Height = 48, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });
        using IGraphicsTextureView view = target.CreateView();
        using var renderer = new UiImageLayerRenderer(device);
        UiHostedDrawingSource.LayerPlacement[] placements =
        [
            new(new Layer(first.View.Texture, bounds), 1, Matrix3x2.Identity, new(5, 2, 30, 36)),
            new(new Layer(second.View.Texture, bounds), 2, Matrix3x2.Identity, new(15, 12, 25, 27)),
        ];
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
        var transition = new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = color };

        // Record, populate the retained raster and finally reuse it during composition.
        for (int i = 0; i < 3; i++)
        {
            using IUiDrawingPreview preview = renderer.Capture(placements);
            UiPreviewSubmit? submit = await preview.PrepareAsync(snapshot, new() { View = view }, transition);
            Assert.NotNull(submit);
            using var frame = new UiHostPresenter.Frame(Guid.NewGuid());
            await frame.SubmitPreviewAsync(submit);
            await frame.DrainAsync();
            preview.OnFrameSubmitted();
            transition = transition with { BeforeState = TextureState.ColorAttachment, Before = color };
        }

        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = 64 * 48 * 4, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        commands.Barrier(transition with { BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = color, After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
        commands.CopyTextureToBuffer(new() { Texture = target, Width = 64, Height = 48 }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = 256, RowsPerImage = 48 });
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        byte[] actual = new byte[64 * 48 * 4];
        readback.CopyTo(actual);
        readback.Unmap();
        byte[] expected = new byte[actual.Length];
        for (int y = 0; y < 48; y++)
        {
            for (int x = 0; x < 64; x++)
            {
                int channel = y is >= 20 and < 25 ? 2
                    : x is >= 15 and < 40 && y is >= 12 and < 39 ? 1
                    : x is >= 5 and < 35 && x is not (>= 12 and < 18) && y is >= 2 and < 38 ? 2 : 0;
                int offset = ((y * 64) + x) * 4;
                expected[offset + channel] = 255;
                expected[offset + 3] = 255;
            }
        }

        Assert.Equal(expected, actual);

        DrawList2D Rect(Rect2D rect, SRgba<float> fill)
        {
            canvas.Begin();
            canvas.FillRect(rect, fill);
            return canvas.End();
        }
    }

    /// <summary>Checks staged preparation and visual-image updates use retained GPU owners.</summary>
    /// <returns>The asynchronous GPU verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [IntegrationGpuFact]
    public async Task WgpuCandidateAndVisualLayersUseRetainedFramesAsync()
    {
        using var device = WgpuDevice.Create();
        using var presenter = new UiHostPresenter(device, default);
        using var surface = new UiSurface(Rectangle(fill: new SRgba<float>(1, 0, 0, 1)));
        surface.SetViewport(new(16, 16));
        using UiDrawingScene2D retained = surface.CreateDrawingScene();
        retained.Update();
        using DrawingSnapshot2D candidate = retained.Scene.CaptureSnapshot();
        await presenter.PrepareCandidateAsync(candidate, 16, 16);
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        DrawList2D fragment = canvas.End();
        using var reservation = new Reservation();
        using UiVisualSnapshot? image = await presenter.CaptureVisualAsync(fragment, 16, 16, reservation);
        Assert.NotNull(image);
        Assert.False(reservation.Released);
        await presenter.UpdateVisualAsync(image, fragment, []);
        await presenter.DrainVisualsAsync();
        image.Dispose();
        Assert.True(reservation.Released);
    }

    /// <summary>Checks reuse, translucent overlap, clip, DPI, placement, visibility and generation rebuild.</summary>
    /// <returns>The asynchronous GPU verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [IntegrationGpuFact]
    public async Task WgpuHostedRetainedMatchesDirectPixelsAsync()
    {
        using var device = WgpuDevice.Create();
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
        using var directRenderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
        using var surface = new UiSurface(Panel()[Rectangle(width: 14, height: 12, fill: new SRgba<float>(1, 0, 0, 1)), Rectangle(width: 9, height: 18, fill: new SRgba<float>(0, 0, 1, 0.5f))]);
        using var overlay = new UiSurface(Rectangle(fill: new SRgba<float>(0, 1, 0, 0.5f)));
        surface.SetViewport(new(20, 20));
        overlay.SetViewport(new(10, 10));
        var state = new UiWindowSourceSnapshot(1, null, new(64, 48), Vector2.One, true, true, false, Guid.NewGuid());
        var source = new UiHostedDrawingSource(() => state);
        var view = new UiWindowPresentationView(new(source.SourceId, 1), source.SourceId, UiWindowRole.Normal, new(2, 3, 20, 20), new(0, 0, 40, 30), new(1.5f, 1.5f), 1, true);
        UiWindowPresentationView top = view with { Window = new(source.SourceId, 2), BoundsInPresentation = new(5, 6, 10, 10), StackingOrder = 1 };
        await using IUiWindowPresentation one = await source.PreparePresentationAsync(view, surface, default);
        await using IUiWindowPresentation two = await source.PreparePresentationAsync(top, overlay, default);
        for (int frame = 0; frame < 16; frame++)
        {
            if (frame == 2)
            {
                surface.Rebuild(Panel(clipToBounds: true)[Rectangle(width: 12, height: 9, fill: new SRgba<float>(0, 0, 1, 1))]);
                view = view with { BoundsInPresentation = new(7, 4, 20, 20), ClipInPresentation = new(9, 1, 12, 16), Scale = new(2, 1.5f) };
                one.Update(view);
            }

            if (frame == 3)
            {
                var line = new ChartSeries("line", "Line", new ChartPoint[] { new(0, 5), new(10, 5) }, new(0, 0, 1, 1));
                surface.Rebuild(Lumyte.UI.Charts.Compose.LineChart(viewport: new ChartViewport(0, 10, 0, 10), series: new[] { line }, strokeWidth: 2));
            }

            if (frame == 4)
            {
                var outside = new ChartSeries("line", "Line", new ChartPoint[] { new(0, 10.5), new(10, 10.5) }, new(0, 0, 1, 1));
                surface.Rebuild(Lumyte.UI.Charts.Compose.LineChart(viewport: new ChartViewport(0, 10, 0, 10), series: new[] { outside }, strokeWidth: 4));
            }

            if (frame == 5)
            {
                var points = new ChartSeries("points", "Points", new ChartPoint[] { new(0, 0), new(5, 5), new(10.5, 10) }, new(1, 0, 0, 0.5f));
                surface.Rebuild(Lumyte.UI.Charts.Compose.ChartScale(viewport: new ChartViewport(0, 10, 0, 10))[
                    Lumyte.UI.Charts.Compose.LinePlot(series: new[] { points }, strokeWidth: 2),
                    Lumyte.UI.Charts.Compose.ScatterPlot(series: new[] { points }, markerSize: 4)]);
            }

            if (frame == 6)
            {
                var labels = new ChartPixelLabels();
                var points = new ChartSeries("points", "Points", new ChartPoint[] { new(0, 0), new(5, 5), new(10, 10) }, new(0, 0, 1, 1));
                surface.Rebuild(Lumyte.UI.Charts.Compose.LineChart(
                    viewport: new ChartViewport(0, 10, 0, 10),
                    series: new[] { points },
                    axes: new ChartAxes(labels),
                    legend: new ChartLegendOptions(labels)));
                view = view with { BoundsInPresentation = new(2, 3, 40, 30), ClipInPresentation = new(0, 0, 64, 48), Scale = Vector2.One };
                one.Update(view);
                top = top with { IsVisible = false };
            }

            if (frame == 7)
            {
                var labels = new ChartPixelLabels();
                var points = new ChartSeries("points", "Points", new ChartPoint[] { new(0, 0), new(5, 5), new(10, 10) }, new(0, 0, 1, 1));
                surface.Rebuild(Lumyte.UI.Charts.Compose.LineChart(
                    viewport: new ChartViewport(0, 10, 0, 10),
                    series: new[] { points },
                    axes: new ChartAxes(labels),
                    legend: new ChartLegendOptions(labels),
                    inspection: new ChartInspection(labels)));
                view = view with { BoundsInPresentation = new(2, 3, 60, 40), ClipInPresentation = new(0, 0, 64, 48), Scale = Vector2.One };
                one.Update(view);
                surface.SetViewport(new(60, 40));
                surface.UpdateLayout();
                surface.Dispatch(new UiPointerInput(10, UiPointerPhase.Move, new(35, 9)));
                Assert.NotNull(Assert.IsType<LineChartElement>(surface.RootElement).Selection);
            }

            if (frame == 8 || frame == 10 || frame == 12 || frame == 14)
            {
                var points = new ChartSeries("navigation", "Navigation", new ChartPoint[] { new(0, 0), new(5, 8), new(10, 2) }, new(0, 0, 1, 1));
                surface.Rebuild(frame == 8 || frame == 12
                    ? Lumyte.UI.Charts.Compose.LineChart(viewport: new ChartViewport(0, 10, 0, 10), series: new[] { points }, navigation: new ChartNavigation())
                    : Lumyte.UI.Charts.Compose.ScatterChart(viewport: new ChartViewport(0, 10, 0, 10), series: new[] { points }, navigation: new ChartNavigation()));
                surface.UpdateLayout();
                if (frame < 12)
                {
                    surface.Dispatch(new UiWheelInput(new(30, 20), new(0, -100)));
                }
                else
                {
                    surface.Dispatch(new UiPointerInput(21, UiPointerPhase.Down, new(20, 20)) { Device = UiPointerDevice.Touch });
                    surface.Dispatch(new UiPointerInput(22, UiPointerPhase.Down, new(40, 20)) { Device = UiPointerDevice.Touch });
                    surface.Dispatch(new UiPointerInput(21, UiPointerPhase.Move, new(10, 20)) { Device = UiPointerDevice.Touch });
                    surface.Dispatch(new UiPointerInput(22, UiPointerPhase.Move, new(50, 20)) { Device = UiPointerDevice.Touch });
                }

                surface.UpdateLayout();
            }

            if (frame == 9 || frame == 11)
            {
                surface.Dispatch(new UiPointerInput(11, UiPointerPhase.Down, new(30, 20)));
                surface.Dispatch(new UiPointerInput(11, UiPointerPhase.Move, new(36, 24)));
                surface.UpdateLayout();
                surface.Dispatch(new UiPointerInput(11, UiPointerPhase.Up, new(36, 24)));
            }

            if (frame == 13 || frame == 15)
            {
                surface.Dispatch(new UiPointerInput(22, UiPointerPhase.Up, new(50, 20)) { Device = UiPointerDevice.Touch });
                surface.Dispatch(new UiPointerInput(21, UiPointerPhase.Move, new(16, 24)) { Device = UiPointerDevice.Touch });
                surface.UpdateLayout();
                surface.Dispatch(new UiPointerInput(21, UiPointerPhase.Cancel, default) { Device = UiPointerDevice.Touch });
            }

            ChartViewport? navigated = surface.RootElement switch
            {
                LineChartElement line => line.Viewport,
                ScatterChartElement scatter => scatter.Viewport,
                _ => null,
            };
            top = top with { IsVisible = frame != 3 && frame != 6 && frame < 7 };
            two.Update(top);
            using DrawingSnapshot2D scene = source.RecordRetainedFrame(frame == 4 ? 1ul : 0ul);
            source.CompleteFrame();
            if (frame == 7)
            {
                Assert.NotNull(Assert.IsType<LineChartElement>(surface.RootElement).Selection);
            }

            if (frame >= 8)
            {
                ChartViewport? published = surface.RootElement is LineChartElement line ? line.Viewport : ((ScatterChartElement)surface.RootElement).Viewport;
                Assert.Equal(navigated, published);
                Assert.True(published!.MaximumX - published.MinimumX < 10);
            }

            var canvas = new Canvas2D();
            canvas.Begin();
            Record(surface, view);
            if (top.IsVisible)
            {
                Record(overlay, top);
            }

            DrawList2D direct = canvas.End();
            byte[] actual = await RenderAsync(scene, null, renderer);
            byte[] expected = await RenderAsync(null, direct, directRenderer);
            Assert.Equal(expected, actual);

            void Record(UiSurface content, UiWindowPresentationView placement)
            {
                canvas.Save();
                canvas.Scale(placement.Scale);
                canvas.ClipRect(placement.ClipInPresentation);
                canvas.Translate(new(placement.BoundsInPresentation.X, placement.BoundsInPresentation.Y));
                content.Record(canvas);
                canvas.Restore();
            }
        }

        Assert.True(renderer.RetentionStatistics.ReusedRuns > 0);

        async Task<byte[]> RenderAsync(DrawingSnapshot2D? scene, DrawList2D? direct, Renderer2D draw)
        {
            using IGraphicsTexture target = device.CreateTexture(new() { Width = 64, Height = 48, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });
            using IGraphicsTextureView targetView = target.CreateView();
            var description = new RenderTarget2D { View = targetView, LoadOp = AttachmentLoadOp.Clear, ClearColor = new(0, 0, 0, 1) };
            PreparedDrawingFrame2D? retained = scene is null ? null : await draw.PrepareAsync(scene, description);
            using PreparedDraw2D? prepared = direct is null ? null : await draw.PrepareAsync(direct, description);
            using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = 64 * 48 * 4, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
            var copy = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
            commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = color });
            if (retained is not null)
            {
                retained.Record(commands);
            }
            else
            {
                prepared!.Record(commands);
            }

            commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = color, After = copy });
            commands.CopyTextureToBuffer(new() { Texture = target, Width = 64, Height = 48 }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = 256, RowsPerImage = 48 });
            commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
            commands.Finish();
            using IGraphicsSubmission submission = device.Queue.Submit([commands]);
            retained?.AttachSubmission(submission);
            await submission.WaitAsync();
            commands.Dispose();
            retained?.Retire();
            retained?.Dispose();
            await readback.MapAsync();
            byte[] bytes = new byte[checked((int)readback.Count)];
            readback.CopyTo(bytes);
            readback.Unmap();
            return bytes;
        }
    }
}
