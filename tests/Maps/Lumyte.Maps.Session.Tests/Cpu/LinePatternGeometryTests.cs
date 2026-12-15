using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Offset and gap geometry use a single source-phase image frame and atomic bounded recording.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Literal or feature/camera side bands share one image centerline, including bounded miter bends.</summary>
    /// <param name="gap">Center gap in logical pixels.</param>
    /// <param name="offset">Signed centerline displacement.</param>
    /// <param name="bend">Whether the source turns ninety degrees.</param>
    /// <returns>Native image-frame, source-phase and independently displaced stroke geometry checks.</returns>
    [Theory]
    [InlineData(0, 10, false)]
    [InlineData(20, 10, false)]
    [InlineData(20, -10, true)]
    public async Task LinePatternGapOffsetAsync(int gap, int offset, bool bend)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("{\"Road\":{\"x\":0,\"y\":0,\"width\":2,\"height\":2}}", 16, 16);
        var sprites = new Dictionary<string, MapPreparedSprite> { ["Road"] = new(new(view, sampler), manifest.Entries["Road"]) };
        string extra = ",\"line-offset\":[\"case\",[\"has\",\"name\"]," + offset + ",0],\"line-gap-width\":[\"step\",[\"zoom\"]," + gap + ",1,0]";
        MapStyle style = MapLibreStyle.ParseWithRasterIcons(PatternDocument("\"Road\"", extra), "schema", "v1", "osm", sprites);
        MapTileContent content = GradientContent(new([0.2, 0.7, 0.8], 1));
        if (bend)
        {
            MapTileFeature feature = content.Layers[0].Features[0] with { Paths = [new([new(256, 512), new(512, 512), new(512, 768)], false) { LineMetrics = new([0.2, 0.7, 0.8], 1) }] };
            content = content with { Layers = [new("roads", 1024, [feature])] };
        }

        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: content);
        StrokePathCommand2D[] strokes = GradientStrokes(scene).Where(stroke => stroke.Path.Segments[0].P0.X == 0).ToArray();
        Assert.Equal(gap > 0 ? 2 : 1, strokes.Length);
        float side = gap > 0 ? (gap + 8) / 2f : 0;
        float outer = gap > 0 ? gap + 16 : 8;
        Assert.Equal(128 + offset - side, strokes[0].Path.Segments[0].P0.Y);
        if (gap > 0)
        {
            Assert.Equal(128 + offset + side, strokes[1].Path.Segments[0].P0.Y);
        }

        foreach (StrokePathCommand2D stroke in strokes)
        {
            OpacityPaintNode2D alpha = Assert.IsType<OpacityPaintNode2D>(stroke.Paint.Root);
            PolylineImagePaintNode2D image = Assert.IsType<PolylineImagePaintNode2D>(alpha.Child);
            Assert.Equal(0.5f, alpha.Opacity);
            Assert.Equal(128 + offset, image.Points[0].Y);
            Assert.Equal(4, image.Pattern.PatternToLocal.M11);
            Assert.Equal(outer / 2, image.Pattern.PatternToLocal.M22);
            Assert.Equal(-outer / 2, image.Pattern.PatternToLocal.M32);
            Assert.InRange(Math.Abs(image.Pattern.PatternToLocal.M31 + 6.4), 0, 0.0001);
            if (bend)
            {
                Assert.Equal(128 - offset, image.Points[1].X);
                Assert.Equal(128 + offset, image.Points[1].Y);
            }
        }
    }

    /// <summary>Invalid resolved offsets, gaps, envelopes and doubled preparation reservations fail before canvas writes.</summary>
    /// <param name="mode">Invalid geometry or reservation contract.</param>
    /// <returns>Empty drawing list with no earlier partial pattern.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task LinePatternGapAtomicAsync(int mode)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("{\"Road\":{\"x\":0,\"y\":0,\"width\":2,\"height\":2}}", 16, 16);
        var sprites = new Dictionary<string, MapPreparedSprite> { ["Road"] = new(new(view, sampler), manifest.Entries["Road"]) };
        string extra = mode == 0 ? ",\"line-offset\":[\"literal\",513]"
            : mode == 1 ? ",\"line-gap-width\":[\"literal\",-1]"
            : mode == 2 ? ",\"line-offset\":512,\"line-gap-width\":512" : ",\"line-gap-width\":20";
        string json = PatternDocument("\"Road\"", extra);
        if (mode == 2)
        {
            json = json.Replace("[\"interpolate\",[\"linear\"],[\"zoom\"],0,8,2,16]", "500", StringComparison.Ordinal);
        }

        MapStyle style = MapLibreStyle.ParseWithRasterIcons(json, "schema", "v1", "osm", sprites);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), mode == 3 ? new() { MaxRecordingCpuBytes = 8192 } : null, content: GradientContent(new([0, 0.5, 1], 1)));
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }
}
