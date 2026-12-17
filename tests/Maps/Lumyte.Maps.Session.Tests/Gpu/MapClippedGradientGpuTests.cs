using System.Numerics;
using System.Text;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Maps.Mvt;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Prepared adjacent source tiles retain native gradient color continuity without local renormalization.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Full versus two clipped paths render matching source colors including their seam and retained transforms.</summary>
    /// <returns>Nine native readbacks at three DPI scales.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task ClippedSourceGradientPixelsAsync()
    {
        byte[] input = Encoding.UTF8.GetBytes("""{"type":"FeatureCollection","features":[{"type":"Feature","properties":{},"geometry":{"type":"LineString","coordinates":[[-90,-10],[0,-10],[90,-10]]}}]}""");
        var gradient = new MapLineGradient(MapStyleExpression.ParseLineGradient("[\"interpolate\",[\"linear\"],[\"line-progress\"],0,\"red\",1,\"blue\"]"));
        DrawList2D whole = Prepare(false);
        DrawList2D clipped = Prepare(true);
        using var device = VulkanDevice.Create();
        using var retained = new DrawingScene2D();
        DrawingNodeId2D node = retained.Insert(retained.Root, 0, clipped);
        retained.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
        using DrawingSceneReadLease2D borrow = retained.Borrow();
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            byte[] expected = await RenderAsync(device, Shift(whole), null, dpi);
            byte[] actual = await RenderAsync(device, Shift(clipped), null, dpi);
            for (int index = 0; index < expected.Length; index++)
            {
                Assert.True(Math.Abs(expected[index] - actual[index]) <= 1, $"DPI{dpi} byte{index}: expected{expected[index]}, actual{actual[index]}");
            }

            Pixel(actual, dpi, 40, 90, 0, 0, 0);
            int seam = (((int)(46 * dpi) * (int)(512 * dpi)) + (int)(256 * dpi)) * 4;
            Assert.InRange((int)actual[seam], 88, 96);
            Assert.InRange((int)actual[seam + 2], 88, 96);
            Assert.Equal(actual, await RenderAsync(device, null, borrow, dpi));
        }

        DrawList2D Prepare(bool cut)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.FillRect(new(0, 0, 512, 128), new Lumyte.Mathematics.Colors.SRgba<float>(0, 0, 0, 1));
            for (int x = 0; x < (cut ? 2 : 1); x++)
            {
                MapTileContent content = cut ? GeoJsonLineTilePreparation.Parse(input, new(1, x, 1), new("clip"), "roads", buffer: (int)(GeoJsonLinePreparation.WorldExtent / 32))
                    : GeoJsonLinePreparation.Parse(input, new("clip"), "roads");
                canvas.Save();
                if (cut)
                {
                    canvas.ClipOwnershipRect(new(x * 256, 0, 256, 128));
                }

                MapTileLayer layer = content.Layers[0];
                foreach (MapTilePath path in layer.Features[0].Paths)
                {
                    Vector2[] points = path.Points.Select(point => new Vector2((float)((point.X * (cut ? 256d : 512d) / layer.Extent) + (x * 256)), (float)((point.Y * (cut ? 256d : 512d) / layer.Extent) + (cut ? 32 : -224)))).ToArray();
                    var builder = new PathBuilder2D();
                    builder.MoveTo(points[0]);
                    foreach (Vector2 point in points.Skip(1))
                    {
                        builder.LineTo(point);
                    }

                    canvas.StrokePath(builder.Build(), gradient.CreatePaint(points, path.LineMetrics!, 0.5f), new() { Width = 8 });
                }

                canvas.Restore();
            }

            return canvas.End();
        }

        static DrawList2D Shift(DrawList2D draw)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
            canvas.Replay(draw);
            return canvas.End();
        }
    }
}
