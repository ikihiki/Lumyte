using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks screen-tiled scanline resolve against the unchanged physical sample grid.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Screen tiles preserve painter order, holes and transformed retained viewport content.</summary>
    /// <returns>Exact pixel comparisons on Direct3D12 and Wgpu.</returns>
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task ScanlineScreenTilesPreservePlacedViewportPixelsAsync()
    {
        TextureDesc description = new() { Width = 301, Height = 197, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        DrawingTilingOptions2D[] options =
        [
            new() { TileSizePixels = 32 },
            new() { TileSizePixels = 128 },
            new() { TileSizePixels = 256 },
            new() { TileSizePixels = 32, MaxPlanBytes = 1 },
        ];
        (DrawingCamera2D Camera, float Rotation)[] placements =
        [
            (new(0, 0, 1.25), 0),
            (new(8.375, 3.125, 1.25), 0),
            (new(-5.125, 6.375, 0.75), 0.17f),
            (new(2.25, -4.125, 1), -0.13f),
        ];
        foreach (bool direct in new[] { true, false }.Where(direct => !direct || OperatingSystem.IsWindows()))
        {
            // Untiled Wgpu mixed fill/stroke loses the device when downscaling and rotating.
            (DrawingCamera2D Camera, float Rotation)[] activePlacements = direct ? placements : placements[..2];
            using IDisposable owner = direct ? Direct3D12Device.Create(new() { EnableDebugLayer = true }) : WgpuDevice.Create();
            var device = (IGraphicDevice)owner;
            using var scene = new DrawingScene2D();
            var canvas = new Canvas2D();
            canvas.Begin();
            var background = new PathBuilder2D();
            Box(background, 0, 0, 301, 197);
            canvas.FillPath(background.Build(), new SRgba<float>(0.12f, 0.18f, 0.28f, 1));
            scene.Insert(scene.Root, 0, canvas.End());
            DrawingNodeId2D group = scene.AddGroup(scene.Root, 1);
            DrawingViewport2D viewport = scene.AddViewport(group, 0, new(7.25f, 5.5f, 286, 184));
            DrawingNodeId2D content = viewport.Insert(0, Content(), new(0, 0, 256, 164));
            viewport.SetWorldOffset(content, new(9.25, 3.75));
            canvas.Begin();
            canvas.FillRect(new(0, 0, 301, 7), new SRgba<float>(0, 0.8f, 0.1f, 0.7f));
            scene.Insert(scene.Root, 2, canvas.End());
            var expected = new List<byte[]>();
            using (var resources = new DrawingPipelineResources2D(device))
            {
                await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
                using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.GpuScanline).Build(session);
                foreach ((DrawingCamera2D camera, float rotation) in activePlacements)
                {
                    Place(camera, rotation);
                    using IGraphicsTexture texture = device.CreateTexture(description);
                    expected.Add(await RenderAsync(device, session, renderer, resources, scene, texture, description));
                }
            }

            foreach (DrawingTilingOptions2D tiling in options)
            {
                using var resources = new DrawingPipelineResources2D(device);
                await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
                using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.CreateGpuScanline(tiling)).Build(session);
                for (int index = 0; index < activePlacements.Length; index++)
                {
                    Place(activePlacements[index].Camera, activePlacements[index].Rotation);
                    using IGraphicsTexture texture = device.CreateTexture(description);
                    byte[] actual = await RenderAsync(device, session, renderer, resources, scene, texture, description);
                    Assert.Equal(expected[index].Length, actual.Length);
                    int mismatch = Enumerable.Range(0, actual.Length).FirstOrDefault(offset => actual[offset] != expected[index][offset], -1);
                    Assert.True(mismatch < 0, $"direct={direct}, tile={tiling.TileSizePixels}, budget={tiling.MaxPlanBytes}, placement={index}, byte={mismatch}: expected={(mismatch < 0 ? 0 : expected[index][mismatch])}, actual={(mismatch < 0 ? 0 : actual[mismatch])}");
                }
            }

            void Place(DrawingCamera2D camera, float rotation)
            {
                viewport.SetCamera(camera);
                scene.SetTransform(group, Matrix3x2.CreateRotation(rotation, new(150.5f, 98.5f)));
            }
        }

        static DrawList2D Content()
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.ClipRect(new(1.375f, 2.625f, 251.25f, 158.5f));
            var hole = new PathBuilder2D();
            Box(hole, 4.125f, 4.375f, 251.875f, 158.625f);
            Box(hole, 31.875f, 31.625f, 160.125f, 128.375f);
            canvas.FillPath(hole.Build(), new SRgba<float>(0.9f, 0.15f, 0.1f, 0.65f), FillRule2D.EvenOdd);
            var overlay = new PathBuilder2D();
            Box(overlay, 24.375f, 16.125f, 220.625f, 141.875f);
            canvas.FillPath(overlay.Build(), new SRgba<float>(0.1f, 0.4f, 0.9f, 0.45f));
            var line = new PathBuilder2D();
            line.MoveTo(new(9.125f, 72.375f));
            line.LineTo(new(244.875f, 120.625f));
            canvas.StrokePath(line.Build(), new SRgba<float>(0.95f, 0.85f, 0.1f, 0.8f), new() { Width = 7.5f });
            var crossed = new PathBuilder2D();
            crossed.MoveTo(new(16.125f, 20.375f));
            crossed.LineTo(new(240.875f, 146.625f));
            crossed.LineTo(new(16.125f, 146.625f));
            crossed.LineTo(new(240.875f, 20.375f));
            crossed.Close();
            canvas.FillPath(crossed.Build(), new SRgba<float>(0.15f, 0.8f, 0.25f, 0.35f), FillRule2D.NonZero);
            return canvas.End();
        }

        static void Box(PathBuilder2D path, float left, float top, float right, float bottom)
        {
            path.MoveTo(new(left, top));
            path.LineTo(new(right, top));
            path.LineTo(new(right, bottom));
            path.LineTo(new(left, bottom));
            path.Close();
        }
    }
}
