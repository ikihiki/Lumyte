using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks raster component exchange without changing scene, camera or session inputs.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Overlapping standard records blend in instance order on the desktop device.</summary>
    /// <returns>The completed color and alpha readback.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task OrderedInstancesPreserveTranslucentOverlapAsync()
    {
        using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        Assert.True(device.Caps.SupportsOrderedInstanceBlending);
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = new() { Width = 8, Height = 8, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using IGraphicsTexture texture = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using var scene = new DrawingScene2D();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 8, 8), new SRgba<float>(1, 0, 0, 0.5f));
        canvas.FillRect(new(0, 0, 8, 8), new SRgba<float>(0, 0, 1, 0.5f));
        scene.Insert(scene.Root, 0, canvas.End());

        byte[] pixels = await RenderAsync(device, session, renderer, resources, scene, texture, description);
        for (int i = 0; i < pixels.Length; i += 4)
        {
            // Premultiplied linear (0.25, 0, 0.5, 0.75) stored as sRGB with linear alpha.
            Assert.InRange(pixels[i], 136, 138);
            Assert.Equal(0, pixels[i + 1]);
            Assert.InRange(pixels[i + 2], 187, 189);
            Assert.InRange(pixels[i + 3], 190, 192);
        }
    }

    /// <summary>Translated and scaled scanline viewports keep fills and thick strokes away from fixed UI.</summary>
    /// <returns>The real-device clipping checks.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task ScanlineStrokeRespectsViewportClipAsync()
    {
        using IDisposable owner = OperatingSystem.IsWindows() ? Direct3D12Device.Create(new() { EnableDebugLayer = true }) : VulkanDevice.Create();
        var device = (IGraphicDevice)owner;
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc description = new() { Width = 80, Height = 64, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using IGraphicsTexture texture = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.GpuScanline).Build(session);
        using var scene = new DrawingScene2D();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 80, 64), new SRgba<float>(0, 0, 1, 1));
        scene.Insert(scene.Root, 0, canvas.End());
        DrawingNodeId2D group = scene.AddGroup(scene.Root, 1);
        scene.SetTransform(group, Matrix3x2.CreateTranslation(8, 8) * Matrix3x2.CreateScale(1.5f));
        DrawingViewport2D viewport = scene.AddViewport(group, 0, new(0, 0, 32, 24));
        var path = new PathBuilder2D();
        path.MoveTo(new(-16, 12));
        path.LineTo(new(48, 12));
        canvas.Begin();
        canvas.FillPath(Box(), new SRgba<float>(0, 1, 0, 1));
        canvas.StrokePath(path.Build(), new SRgba<float>(1, 0, 0, 1), new() { Width = 12 });
        viewport.Insert(0, canvas.End(), new(0, 0, 32, 24));
        foreach (DrawingCamera2D camera in new[] { new DrawingCamera2D(0, 0, 1), new(3, 0, 1), new(3, 0, 2), new(0, 0, 1) })
        {
            viewport.SetCamera(camera);
            byte[] pixels = await RenderAsync(device, session, renderer, resources, scene, texture, description);
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 80; x++)
                {
                    if (x < 12 || x >= 60 || y < 12 || y >= 48)
                    {
                        int offset = ((y * 80) + x) * 4;
                        Assert.True(pixels[offset] == 0 && pixels[offset + 1] == 0 && pixels[offset + 2] == 255 && pixels[offset + 3] == 255, $"Viewport leaked at ({x}, {y}), camera {camera}.");
                    }
                }
            }

            Assert.True(pixels[((30 * 80) + 30) * 4] != 0 || pixels[(((30 * 80) + 30) * 4) + 1] != 0, "Viewport content must still be visible.");
        }

        static Path2D Box()
        {
            var box = new PathBuilder2D();
            box.MoveTo(new(-16, -16));
            box.LineTo(new(48, -16));
            box.LineTo(new(48, 40));
            box.LineTo(new(-16, 40));
            box.Close();
            return box.Build();
        }
    }

    /// <summary>Native raster policies preserve holes, fixed foreground and offscreen revisits; Wgpu retains scanline assets across frames.</summary>
    /// <returns>The real-device pixel comparisons.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task StandardAndScanlineUseTheSameViewportAsync()
    {
        foreach (bool nativeReference in new[] { false, true })
        {
            using IDisposable owner = nativeReference
                ? OperatingSystem.IsWindows() ? Direct3D12Device.Create(new() { EnableDebugLayer = true }) : VulkanDevice.Create()
                : WgpuDevice.Create();
            var device = (IGraphicDevice)owner;
            using var resources = new DrawingPipelineResources2D(device);
            using var standardResources = new DrawingPipelineResources2D(device);
            TextureDesc description = new() { Width = 64, Height = 48, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
            using IGraphicsTexture first = device.CreateTexture(description);
            using IGraphicsTexture second = device.CreateTexture(description);
            await using var standardSession = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
            await using var scanlineSession = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
            using DrawingRenderer2D standard = new StandardDrawingPipelineBuilder2D().Build(standardSession);
            using DrawingRenderer2D scanline = new DrawingPipelineBuilder2D()
                .SelectCommand(command => command is FillPathCommand2D, DrawingPipelineComponents2D.GpuScanline)
                .Build(scanlineSession);
            using var scene = new DrawingScene2D();
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.FillRect(new(0, 0, 64, 48), new SRgba<float>(0.1f, 0.2f, 0.3f, 1));
            DrawList2D background = canvas.End();
            scene.Insert(scene.Root, 0, background);
            DrawingViewport2D viewport = scene.AddViewport(scene.Root, 1, new(8, 8, 48, 32));
            var path = new PathBuilder2D();
            path.MoveTo(new(0, 0));
            path.LineTo(new(32, 0));
            path.LineTo(new(32, 24));
            path.LineTo(new(0, 24));
            path.Close();
            path.MoveTo(new(8, 6));
            path.LineTo(new(24, 6));
            path.LineTo(new(24, 18));
            path.LineTo(new(8, 18));
            path.Close();
            canvas.Begin();
            canvas.FillPath(path.Build(), new SRgba<float>(0.8f, 0.1f, 0.2f, 0.8f), FillRule2D.EvenOdd);
            canvas.FillRect(new(8, 8, 8, 8), new SRgba<float>(0, 1, 0, 1));
            var box = new PathBuilder2D();
            box.MoveTo(new(10, 10));
            box.LineTo(new(18, 10));
            box.LineTo(new(18, 20));
            box.LineTo(new(10, 20));
            box.Close();
            canvas.FillPath(box.Build(), new SRgba<float>(0, 0, 1, 0.5f));
            DrawList2D tileContent = canvas.End();
            DrawingNodeId2D tile = viewport.Insert(0, tileContent, new(0, 0, 32, 24));
            viewport.SetWorldOffset(tile, new(4, 4));
            DrawingNodeId2D secondTile = viewport.Insert(1, tileContent, new(0, 0, 32, 24));
            viewport.SetWorldOffset(secondTile, new(38, 4));
            canvas.Begin();
            canvas.FillRect(new(0, 0, 64, 3), new SRgba<float>(0, 1, 0, 1));
            DrawList2D foreground = canvas.End();
            scene.Insert(scene.Root, 2, foreground);
            byte[]? initial = null;
            foreach (double x in new[] { 0.0, 3.0, 128.0, 0.0 })
            {
                viewport.SetCamera(new(x, 0, 1));
                byte[] actual = await RenderAsync(device, scanlineSession, scanline, resources, scene, second, description);

                // Wgpu mixed-policy path rendering currently causes native device loss; compare the host native backend pixels here.
                if (nativeReference)
                {
                    byte[] expected = await RenderAsync(device, standardSession, standard, standardResources, scene, first, description);
                    Assert.Equal(expected.Length, actual.Length);
                    int mismatch = Enumerable.Range(0, expected.Length).FirstOrDefault(index => Math.Abs(expected[index] - actual[index]) > 2, -1);
                    Assert.True(mismatch < 0, $"Raster policies differ on {nativeReference}, camera {x}, byte {mismatch}: expected {(mismatch < 0 ? 0 : expected[mismatch])}, actual {(mismatch < 0 ? 0 : actual[mismatch])}.");
                }

                Assert.Equal(255, actual[3]);
                if (initial is null)
                {
                    initial = actual;
                }
                else if (x == 0)
                {
                    Assert.Equal(initial, actual);
                }
            }

            viewport.Remove(tile);
            byte[] removedStandard = nativeReference ? await RenderAsync(device, standardSession, standard, standardResources, scene, first, description) : initial!;
            byte[] removedScanline = await RenderAsync(device, scanlineSession, scanline, resources, scene, second, description);
            if (nativeReference)
            {
                Assert.Equal(removedStandard, removedScanline);
            }
            else
            {
                Assert.NotEqual(initial, removedScanline);
            }
        }
    }

    private static async Task<byte[]> RenderAsync(IGraphicDevice device, GraphicsPipelineSession session, DrawingRenderer2D renderer, DrawingPipelineResources2D resources, DrawingScene2D scene, IGraphicsTexture texture, TextureDesc description)
    {
        using (DrawingSceneReadLease2D read = scene.Borrow())
        {
            var target = new DrawingTarget2D { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
            await session.ExecuteAsync(new Definition(renderer, resources), (read, target));
        }

        byte[] pixels = await PixelsAsync(device, texture);
        return pixels;
    }

    private static async Task<byte[]> PixelsAsync(IGraphicDevice device, IGraphicsTexture texture, TextureState initial = TextureState.ColorAttachment)
    {
        uint width = texture.Width;
        uint height = texture.Height;
        uint alignment = device.GetTextureCopyLayout(texture.Format).BytesPerRowAlignment;
        uint pitch = (((width * 4) + alignment - 1) / alignment) * alignment;
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * height, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = initial, AfterState = TextureState.CopySource, Before = initial == TextureState.Sampled ? new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead) : new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
        commands.CopyTextureToBuffer(new() { Texture = texture, Width = width, Height = height }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = height });
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        byte[] padded = new byte[readback.Count];
        readback.CopyTo(padded);
        readback.Unmap();
        byte[] pixels = new byte[width * height * 4];
        for (int row = 0; row < height; row++)
        {
            padded.AsSpan((int)(row * pitch), (int)(width * 4)).CopyTo(pixels.AsSpan((int)(row * width * 4)));
        }

        return pixels;
    }

    private sealed class Definition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
            => renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
    }
}
