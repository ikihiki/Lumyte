using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Tests;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Application;
using Xunit;

namespace Lumyte.Graphics.Hosting.Tests;

/// <summary>Checks retained hosted placements against independently recorded direct GPU pixels.</summary>
public sealed class UiImageLayerRenderingTests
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

    private sealed class Layer(IGraphicsTexture texture, Rect2D bounds) : UiImageLayerFrame, IUiImageLayerSource, IUiImageLayer
    {
        public object ImageLayerKey => this;

        public override ReadOnlyMemory<DrawingImagePlacement2D> Images { get; } = new DrawingImagePlacement2D[] { new(texture, bounds, bounds) };

        public IUiImageLayer CreateImageLayer(IGraphicDevice device) => this;

        public UiImageLayerFrame Acquire(Matrix3x2 placement) => this;

        public override void Dispose()
        {
        }
    }

    private sealed class Reservation : IDisposable
    {
        internal bool Released { get; private set; }

        public void Dispose() => Released = true;
    }
}
