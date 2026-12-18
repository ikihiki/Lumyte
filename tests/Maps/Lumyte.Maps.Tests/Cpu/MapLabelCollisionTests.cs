using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks indexed greedy acceptance against an independent ordered rectangle scan.</summary>
public sealed partial class MapLabelCollisionTests
{
    /// <summary>Cell boundaries, touching bounds and large labels preserve order and repeated recording.</summary>
    /// <param name="padding">The collision padding, including the oversized-cell fallback.</param>
    /// <param name="unconditionalFirstPass">Whether earlier non-colliding labels must block the next pass.</param>
    /// <param name="cacheCandidates">Whether the bounded label candidate plan is enabled.</param>
    /// <returns>The public recording comparisons.</returns>
    [Theory]
    [InlineData(0, false, false)]
    [InlineData(2, false, false)]
    [InlineData(5000, false, false)]
    [InlineData(0, true, false)]
    [InlineData(900, true, false)]
    [InlineData(0, false, true)]
    [InlineData(5000, false, true)]
    [InlineData(900, true, true)]
    public async Task IndexedLabelsMatchOrderedRectangleOracleAsync(float padding, bool unconditionalFirstPass, bool cacheCandidates)
    {
        MapPoint[] points = Points();
        var builder = new PathBuilder2D();
        builder.MoveTo(new(0, 0));
        builder.LineTo(new(10, 0));
        builder.LineTo(new(10, 10));
        builder.LineTo(new(0, 10));
        builder.Close();
        var layout = TextLayout2D.FromDrawings("A", new(0, 0, 10, 10), new(0, 0, 10, 10), 1, [new TextGeometry2D(builder.Build(), PaintGraph2D.Solid(new(1, 1, 1, 1)))]);
        var layouts = new Dictionary<string, TextLayout2D> { ["A"] = layout };
        var label = new MapLabelStyle(layouts, avoidCollisions: true, collisionPadding: padding);
        MapStyleLayer[] layers = unconditionalFirstPass
            ? [MapStyleLayer.Labels("poi", new(layouts, avoidCollisions: false, collisionPadding: padding)), MapStyleLayer.Labels("poi", label)]
            : [MapStyleLayer.Labels("poi", label)];
        var style = new MapStyle("collision", "v1", new(0, 0, 0, 1), layers);
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("collision-grid", new Source(), [new Stage(points)], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(), style, new() { MaxRetainedDrawingCpuBytes = cacheCandidates ? 64 * 1024 * 1024 : 0, MaxLabels = 2048, MaxLabelCandidates = 65536, MaxRecordingCpuBytes = 512 * 1024 * 1024 }, [new(0, 0, 0)]);
        map.SetViewport(new(512, 512));
        map.SetCamera(new(0, 0, 0));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (map.PublishedTiles != 1)
        {
            map.Advance();
            await Task.Delay(1, deadline.Token);
        }

        var expected = new List<Vector2>();
        var boxes = new List<(double Left, double Top, double Right, double Bottom)>();
        foreach (MapPoint point in points)
        {
            (double Left, double Top, double Right, double Bottom) box = (point.X - (double)padding, point.Y - (double)padding, point.X + 10.0 + padding, point.Y + 10.0 + padding);
            if (!unconditionalFirstPass && boxes.Any(other => box.Left < other.Right && box.Right > other.Left && box.Top < other.Bottom && box.Bottom > other.Top))
            {
                continue;
            }

            boxes.Add(box);
            expected.Add(new((float)point.X, (float)point.Y));
        }

        for (int repeat = 0; repeat < 3; repeat++)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            map.Record(canvas);
            Assert.Equal(expected, canvas.End().ObservedCommands().OfType<FillPathCommand2D>().Select(command => command.State.Transform.Translation).ToList());
            Assert.Equal(expected.Count, map.LastRecordedLabels);
        }

        Assert.InRange(map.RetainedDrawingCpuBytes, cacheCandidates ? 1 : 0, cacheCandidates ? 64 * 1024 * 1024 : 0);
    }

    /// <summary>Cached line lengths and area anchors keep exact glyph transforms through pan and zoom.</summary>
    /// <param name="reverse">Whether the source line runs backwards.</param>
    /// <param name="area">Whether the source is a polygon with a hole.</param>
    /// <returns>The command-for-command direct path comparison.</returns>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task LinePlansMatchDirectTransformsAsync(bool reverse, bool area)
    {
        MapPoint[] points = area ? [new(64, 64), new(448, 64), new(448, 448), new(64, 448)] : [new(64, 150), new(96, 150), new(96, 150), new(128, 176), new(256, 176), new(448, 128)];
        if (reverse)
        {
            Array.Reverse(points);
        }

        var glyphs = new List<TextDrawing2D>();
        for (int index = 0; index < 3; index++)
        {
            var builder = new PathBuilder2D();
            builder.MoveTo(new(index * 12, 0));
            builder.LineTo(new((index * 12) + 10, 0));
            builder.LineTo(new((index * 12) + 10, 10));
            builder.Close();
            glyphs.Add(new TextGeometry2D(builder.Build(), PaintGraph2D.Solid(new(1, 1, 1, 1))));
        }

        var layout = TextLayout2D.FromDrawings("A", new(0, 0, 34, 10), new(0, 0, 34, 10), 1, glyphs);
        var label = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["A"] = layout }, placement: area ? MapLabelPlacement.PolygonInterior : MapLabelPlacement.AlongLine, haloWidth: 2, repeatDistance: area ? 0 : 60);
        var style = new MapStyle("collision", "line", new(0, 0, 0, 1), [MapStyleLayer.Labels(area ? "landuse" : "roads", label)]);
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("line-plan", new Source(), [new Stage(points, !area, area)], memory, new Runtime());
        await using var direct = new MapSession(manager, new Tiles(), style, new() { MaxRetainedDrawingCpuBytes = 0 }, [new(0, 0, 0)]);
        await using var planned = new MapSession(manager, new Tiles(), style, new(), [new(0, 0, 0)]);
        direct.SetViewport(new(512, 512));
        planned.SetViewport(new(512, 512));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (direct.PublishedTiles != 1 || planned.PublishedTiles != 1)
        {
            direct.Advance();
            planned.Advance();
            await Task.Delay(1, deadline.Token);
        }

        foreach (double zoom in new[] { 0.0, 0.125, 0.25, 0.0 })
        {
            foreach (MapSession map in new[] { direct, planned })
            {
                map.SetCamera(new(0, 0, zoom));
                map.Pan(new(.375f, -.125f));
            }

            for (int repeat = 0; repeat < 2; repeat++)
            {
                DrawList2D expected = Record(direct), actual = Record(planned);
                Assert.Equal(direct.LastRecordedLabels, planned.LastRecordedLabels);
                Assert.Equal(expected.ObservedCommands().Count, actual.ObservedCommands().Count);
                for (int index = 0; index < expected.ObservedCommands().Count; index++)
                {
                    DrawingCommand2D a = expected.ObservedCommands()[index], b = actual.ObservedCommands()[index];
                    Assert.Equal(a.GetType(), b.GetType());
                    Assert.Equal(a.State.Transform, b.State.Transform);
                    if (a is FillPathCommand2D fill)
                    {
                        Assert.Same(fill.Path, Assert.IsType<FillPathCommand2D>(b).Path);
                    }
                    else if (a is StrokePathCommand2D stroke)
                    {
                        Assert.Same(stroke.Path, Assert.IsType<StrokePathCommand2D>(b).Path);
                        Assert.Equal(stroke.Style, ((StrokePathCommand2D)b).Style);
                    }
                }
            }
        }

        Assert.InRange(planned.RetainedDrawingCpuBytes, 1, 64 * 1024 * 1024);
    }
}
