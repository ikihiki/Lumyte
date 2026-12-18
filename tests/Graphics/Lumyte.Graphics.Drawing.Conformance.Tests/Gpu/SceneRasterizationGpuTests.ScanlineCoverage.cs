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

/// <summary>Checks scanline interval cooperation against independent scalar coverage.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Wide spans, holes, coincident crossings and large prefix sums retain all sixteen coverage samples.</summary>
    /// <returns>Readback comparisons on Direct3D12 and Wgpu.</returns>
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task ScanlineCooperativeIntervalsMatchScalarCoverageAsync()
    {
        const int Width = 512, Height = 96;
        Vector2[][][] cases =
        [
            [Rectangle(7.125f, 7.125f, 501.875f, 88.875f)],
            [Rectangle(7.125f, 7.125f, 501.875f, 88.875f), Rectangle(111.375f, 20.375f, 388.625f, 71.625f).Reverse().ToArray()],
            [Rectangle(7.125f, 7.125f, 501.875f, 88.875f), Rectangle(111.375f, 20.375f, 388.625f, 71.625f), Rectangle(111.375f, 20.375f, 388.625f, 71.625f).Reverse().ToArray()],
            Enumerable.Range(0, 12).Select(index => Rectangle(5.125f + (index * 41), 7.125f, 35.875f + (index * 41), 88.875f)).ToArray(),
            Enumerable.Range(0, 4).Select(index => Rectangle(7.125f + (index * 50), 14.125f, 501.875f - (index * 50), 82.875f)).ToArray(),
            [[new(8.15625f, 8.125f), new(488.15625f, 88.125f), new(8.15625f, 88.125f), new(488.15625f, 8.125f)]],
            Enumerable.Range(0, 70).Select(index => Rectangle(5.125f + (index * 7), 43.125f, 9.875f + (index * 7), 47.875f)).ToArray(),
        ];
        Vector4 clip = new(3.25f, 2.375f, 506.625f, 92.625f);
        foreach (bool direct in new[] { true, false }.Where(direct => !direct || OperatingSystem.IsWindows()))
        {
            using IDisposable owner = direct ? Direct3D12Device.Create(new() { EnableDebugLayer = true }) : WgpuDevice.Create();
            var device = (IGraphicDevice)owner;
            using var resources = new DrawingPipelineResources2D(device);
            await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
            using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.GpuScanline).Build(session);
            TextureDesc description = new() { Width = Width, Height = Height, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
            for (int caseIndex = 0; caseIndex < cases.Length; caseIndex++)
            {
                foreach (FillRule2D rule in Enum.GetValues<FillRule2D>())
                {
                    foreach (Vector2 shift in new[] { Vector2.Zero, new Vector2(-8.25f, 4.5f) })
                    {
                        var path = new PathBuilder2D();
                        foreach (Vector2[] contour in cases[caseIndex])
                        {
                            path.MoveTo(contour[0]);
                            foreach (Vector2 point in contour.Skip(1))
                            {
                                path.LineTo(point);
                            }

                            path.Close();
                        }

                        var canvas = new Canvas2D();
                        canvas.Begin();
                        canvas.ClipRect(new(clip.X, clip.Y, clip.Z - clip.X, clip.W - clip.Y));
                        canvas.Translate(shift);
                        canvas.FillPath(path.Build(), new SRgba<float>(1, 1, 1, 1), rule);
                        using var scene = new DrawingScene2D();
                        scene.Insert(scene.Root, 0, canvas.End());
                        using IGraphicsTexture texture = device.CreateTexture(description);
                        byte[] pixels = await RenderAsync(device, session, renderer, resources, scene, texture, description);
                        float top = cases[caseIndex].SelectMany(contour => contour).Min(point => point.Y) + shift.Y;
                        float bottom = cases[caseIndex].SelectMany(contour => contour).Max(point => point.Y) + shift.Y;
                        for (int y = 0; y < Height; y++)
                        {
                            for (int x = 0; x < Width; x++)
                            {
                                int covered = 0;
                                for (int sample = 0; sample < 16; sample++)
                                {
                                    double px = x + (((sample % 4) + 0.5) / 4), py = y + (((sample / 4) + 0.5) / 4);
                                    if (px >= clip.X && px < clip.Z && py >= clip.Y && py < clip.W && py >= top && py < bottom && Covered(cases[caseIndex], px - shift.X, py - shift.Y, rule))
                                    {
                                        covered++;
                                    }
                                }

                                double value = pixels[((y * Width) + x) * 4] / 255.0;
                                double linear = value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
                                Assert.True(Math.Abs(linear - (covered / 16.0)) < 0.009, $"direct={direct}, case={caseIndex}, rule={rule}, shift={shift}, pixel={x},{y}: actual={linear}, expected={covered}/16");
                            }
                        }
                    }
                }
            }
        }

        static Vector2[] Rectangle(float left, float top, float right, float bottom)
            => [new(left, top), new(right, top), new(right, bottom), new(left, bottom)];

        static bool Covered(Vector2[][] contours, double x, double y, FillRule2D rule)
        {
            int winding = 0;
            foreach (Vector2[] contour in contours)
            {
                for (int index = 0; index < contour.Length; index++)
                {
                    Vector2 start = contour[index], end = contour[(index + 1) % contour.Length];
                    if (((start.Y <= y && end.Y > y) || (end.Y <= y && start.Y > y)) && start.X + ((y - start.Y) * (end.X - start.X) / (end.Y - start.Y)) > x)
                    {
                        winding += end.Y > start.Y ? 1 : -1;
                    }
                }
            }

            return rule == FillRule2D.EvenOdd ? (winding & 1) != 0 : winding != 0;
        }
    }
}
