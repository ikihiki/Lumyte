using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Native path-distance image sampling and retained transforms; not MapLibre import yet.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Repeat/phase, lateral rows, turn arclength, filters and opacity use independent texture-tap oracles.</summary>
    /// <returns>Twenty-four Vulkan readbacks with exact direct/retained equality at three DPI scales.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task PolylineImagePixelsAsync()
    {
        using var device = VulkanDevice.Create();
        using IGraphicsTexture texture = device.CreateTexture(new() { Width = 4, Height = 4, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.CopyDestination | TextureUsage.Sampled });
        byte[] rgba = new byte[64];
        for (int i = 0; i < 16; i++)
        {
            rgba[i * 4] = 255;
            rgba[(i * 4) + 2] = 255;
            rgba[(i * 4) + 3] = 255;
        }

        byte[][] colors = [[255, 0, 0, 255], [0, 255, 0, 255], [0, 0, 255, 255], [255, 255, 255, 255]];
        for (int i = 0; i < 4; i++)
        {
            colors[i].CopyTo(rgba, ((((i / 2) + 1) * 4) + (i % 2) + 1) * 4);
        }

        uint alignment = device.GetTextureCopyLayout(texture.Format).BytesPerRowAlignment;
        uint pitch = ((16 + alignment - 1) / alignment) * alignment;
        byte[] padded = new byte[pitch * 4];
        for (int row = 0; row < 4; row++)
        {
            rgba.AsSpan(row * 16, 16).CopyTo(padded.AsSpan(row * (int)pitch));
        }

        using (IGraphicsBuffer<byte> upload = device.CreateBuffer<byte>(new() { Count = (ulong)padded.Length, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload }))
        using (IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new()))
        {
            await upload.MapAsync();
            upload.CopyFrom(padded);
            upload.Unmap();
            var read = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
            var write = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
            commands.Barrier(new BufferBarrierDesc<byte> { Buffer = upload.SliceElements(0, upload.Count), Before = new(PipelineStage.Host, ResourceAccess.HostWrite), After = read });
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.CopyDestination, Before = default, After = write });
            commands.CopyBufferToTexture(new() { Buffer = upload.SliceElements(0, upload.Count), BytesPerRow = pitch, RowsPerImage = 4 }, new() { Texture = texture, Width = 4, Height = 4 });
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.CopyDestination, AfterState = TextureState.Sampled, Before = write, After = new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead) });
            commands.Finish();
            using IGraphicsSubmission submitted = device.Queue.Submit([commands]);
            await submitted.WaitAsync();
        }

        using IGraphicsTextureView view = texture.CreateView();
        foreach (ImageFilter2D filter in new[] { ImageFilter2D.Nearest, ImageFilter2D.Linear })
        {
            foreach (float opacity in new[] { 1f, 0.5f })
            {
                var paint = PaintGraph2D.PolylineImagePattern([new(32, 32), new(212, 32), new(212, 96)], new() { View = view, Source = new(1, 1, 2, 2), Filter = filter, TileY = ImageTileMode2D.Clamp, PatternToLocal = Matrix3x2.CreateScale(8) * Matrix3x2.CreateTranslation(3, -8) });
                paint = PaintGraph2D.Opacity(opacity, paint);
                var path = new PathBuilder2D();
                path.MoveTo(new(32, 32));
                path.LineTo(new(212, 32));
                path.LineTo(new(212, 96));
                var canvas = new Canvas2D();
                canvas.Begin();
                canvas.FillRect(new(0, 0, 512, 128), new Lumyte.Mathematics.Colors.SRgba<float>(0, 0, 0, 1));
                canvas.StrokePath(path.Build(), paint, new() { Width = 16, Join = LineJoin2D.Round });
                DrawList2D draw = canvas.End();
                using var retained = new DrawingScene2D();
                DrawingNodeId2D node = retained.Insert(retained.Root, 0, draw);
                retained.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
                using DrawingSceneReadLease2D borrow = retained.Borrow();
                foreach (float dpi in new[] { 1f, 1.5f, 2f })
                {
                    var replay = new Canvas2D();
                    replay.Begin();
                    replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
                    replay.Replay(draw);
                    byte[] pixels = await RenderAsync(device, replay.End(), null, dpi);
                    foreach ((int x, int y) in new[] { (36, 28), (44, 28), (36, 36), (44, 36), (216, 56), (216, 64), (208, 56), (208, 64) })
                    {
                        Vector3 expected = PatternOracle(x, y, dpi, filter) * opacity;
                        int at = (((int)(y * dpi) * (int)(512 * dpi)) + (int)(x * dpi)) * 4;
                        Assert.InRange(Math.Abs(pixels[at] - Encode(expected.X)), 0, 2);
                        Assert.InRange(Math.Abs(pixels[at + 1] - Encode(expected.Y)), 0, 2);
                        Assert.InRange(Math.Abs(pixels[at + 2] - Encode(expected.Z)), 0, 2);
                    }

                    Pixel(pixels, dpi, 280, 90, 0, 0, 0);
                    Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi));
                }
            }
        }
    }

    private static Vector3 PatternOracle(int x, int y, float dpi, ImageFilter2D filter)
    {
        Vector3 sum = default;
        for (int sy = 0; sy < 4; sy++)
        {
            for (int sx = 0; sx < 4; sx++)
            {
                double px = (((int)(x * dpi) + ((sx + 0.5) / 4)) / dpi) - 0.25;
                double py = ((int)(y * dpi) + ((sy + 0.5) / 4)) / dpi;
                double u = y < 40 ? px - 32 : 180 + py - 32;
                double v = y < 40 ? py - 32 : 212 - px;
                double tx = (u - 3) / 8, ty = (v + 8) / 8;
                if (filter == ImageFilter2D.Nearest)
                {
                    sum += Tap((int)Math.Floor(tx), (int)Math.Floor(ty));
                }
                else
                {
                    tx -= 0.5;
                    ty -= 0.5;
                    int ix = (int)Math.Floor(tx), iy = (int)Math.Floor(ty);
                    float fx = (float)(tx - ix), fy = (float)(ty - iy);
                    sum += Vector3.Lerp(Vector3.Lerp(Tap(ix, iy), Tap(ix + 1, iy), fx), Vector3.Lerp(Tap(ix, iy + 1), Tap(ix + 1, iy + 1), fx), fy);
                }
            }
        }

        return sum / 16;

        static Vector3 Tap(int column, int row)
        {
            column = ((column % 2) + 2) % 2;
            row = Math.Clamp(row, 0, 1);
            return ((row * 2) + column) switch { 0 => Vector3.UnitX, 1 => Vector3.UnitY, 2 => Vector3.UnitZ, _ => Vector3.One };
        }
    }

    private static int Encode(float linear) => (int)Math.Round((linear <= 0.0031308 ? linear * 12.92 : (1.055 * Math.Pow(linear, 1 / 2.4)) - 0.055) * 255);
}
