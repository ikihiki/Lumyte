using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual alpha-only distance-field proof for the native 2D pipeline before sprite importer integration.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Alpha distance, arbitrary contour, source isolation, tint and opacity survive rotation and DPI changes.</summary>
    /// <returns>Completed software-Vulkan readback assertions with all resources retained through submission completion.</returns>
    [Trait("Execution", "Gpu")]
    [MapGpuFact]
    public async Task AlphaSdfContourPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        using IGraphicsTexture texture = device.CreateTexture(new() { Width = 4, Height = 2, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination | TextureUsage.Sampled });
        byte[] row = [255, 0, 0, 255, 255, 0, 0, 255, 0, 0, 0, 160, 0, 0, 0, 255];
        uint alignment = device.GetTextureCopyLayout(texture.Format).BytesPerRowAlignment;
        uint pitch = ((16 + alignment - 1) / alignment) * alignment;
        byte[] padded = new byte[pitch * 2];
        row.CopyTo(padded, 0);
        row.CopyTo(padded, (int)pitch);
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
            commands.CopyBufferToTexture(new() { Buffer = upload.SliceElements(0, upload.Count), BytesPerRow = pitch, RowsPerImage = 2 }, new() { Texture = texture, Width = 4, Height = 2 });
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.CopyDestination, AfterState = TextureState.Sampled, Before = write, After = new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead) });
            commands.Finish();
            using IGraphicsSubmission submitted = device.Queue.Submit([commands]);
            await submitted.WaitAsync();
        }

        using IGraphicsTextureView view = texture.CreateView();
        var pattern = new ImagePattern2D { View = view, Source = new(2, 0, 2, 2), PatternToLocal = Matrix3x2.CreateScale(16) };
        foreach (float contour in new[] { 0.5f, 0.75f })
        {
            foreach (float dpi in new[] { 1f, 2f })
            {
                foreach (int rotation in new[] { 0, 90 })
                {
                    var canvas = new Canvas2D();
                    canvas.Begin();
                    canvas.FillRect(new(0, 0, 512, 128), new Lumyte.Mathematics.Colors.SRgba<float>(0, 0, 0, 1));
                    canvas.ConcatTransform(Matrix3x2.CreateRotation(rotation * MathF.PI / 180) * Matrix3x2.CreateTranslation(256, 64));
                    var mask = PaintGraph2D.DistanceField(pattern, 8, PaintGraph2D.Solid(new(0, 1, 0, 0.5f)), DistanceFieldMode2D.Alpha, contour);
                    canvas.FillRect(new(0, 0, 32, 32), mask);
                    byte[] pixels = await RenderAsync(device, canvas.End(), null, dpi);
                    Pixel(pixels, dpi, rotation == 0 ? 264 : 240, rotation == 0 ? 80 : 72, 0, contour == 0.5f ? (byte)188 : (byte)0, 0);
                    Pixel(pixels, dpi, rotation == 0 ? 280 : 240, rotation == 0 ? 80 : 88, 0, 188, 0);
                    Pixel(pixels, dpi, 300, 64, 0, 0, 0);
                }
            }
        }
    }
}
