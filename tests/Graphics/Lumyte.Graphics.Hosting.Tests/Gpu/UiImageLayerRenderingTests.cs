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
    public Task WgpuImageLayersRespectHostClipsAndOrdinaryOverlaysAsync() => VerifyAsync(translucent: false);

    /// <summary>Checks linear premultiplied blending and fractional parent clips against independently calculated pixels.</summary>
    /// <returns>The actual device readback comparison.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [IntegrationGpuFact]
    public Task WgpuImageLayersPreservePremultipliedPainterOrderAsync() => VerifyAsync(translucent: true);

    private static async Task VerifyAsync(bool translucent)
    {
        using var device = WgpuDevice.Create();
        using var presenter = new UiHostPresenter(device, default);
        var canvas = new Canvas2D();
        var bounds = new Rect2D(0, 0, 64, 48);
        var red = new SRgba<float>(1, 0, 0, 1);
        float alpha = translucent ? 0.5f : 1;
        var green = new SRgba<float>(0, 1, 0, alpha);
        var blue = new SRgba<float>(0, 0, 1, alpha);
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
            new(new Layer(first.View.Texture, bounds), 1, Matrix3x2.Identity, translucent ? new(5.25f, 2.75f, 29.5f, 35) : new(5, 2, 30, 36)),
            new(new Layer(second.View.Texture, bounds), 2, Matrix3x2.Identity, translucent ? new(15.75f, 12.25f, 24.5f, 26.5f) : new(15, 12, 25, 27)),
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
                Vector3 pixelColor = Vector3.UnitX;
                if (x is >= 5 and < 35 && y >= (translucent ? 3 : 2) && y < 38)
                {
                    pixelColor = (Vector3.UnitZ * alpha) + (pixelColor * (1 - alpha));
                }

                if (x is >= 12 and < 18)
                {
                    pixelColor = Vector3.UnitX;
                }

                if (x >= (translucent ? 16 : 15) && x < 40 && y is >= 12 and < 39)
                {
                    pixelColor = (Vector3.UnitY * alpha) + (pixelColor * (1 - alpha));
                }

                if (y is >= 20 and < 25)
                {
                    pixelColor = (Vector3.UnitZ * alpha) + (pixelColor * (1 - alpha));
                }

                int offset = ((y * 64) + x) * 4;
                expected[offset] = Encode(pixelColor.X);
                expected[offset + 1] = Encode(pixelColor.Y);
                expected[offset + 2] = Encode(pixelColor.Z);
                expected[offset + 3] = 255;
            }
        }

        if (translucent)
        {
            for (int index = 0; index < actual.Length; index++)
            {
                Assert.InRange(Math.Abs(actual[index] - expected[index]), 0, 1);
            }
        }
        else
        {
            Assert.Equal(expected, actual);
        }

        static byte Encode(float value) => (byte)Math.Round(255 * (value <= 0.0031308f ? 12.92f * value : (1.055f * MathF.Pow(value, 1 / 2.4f)) - 0.055f));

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
