using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Gradient displacement and side strokes preserve original fractions under shared bounded line policies.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Literal/feature/camera offset and gap use the ordinary lateral geometry while preserving source fractions.</summary>
    /// <param name="gap">Center gap.</param>
    /// <param name="offset">Signed offset.</param>
    /// <param name="expressions">Whether geometry settings resolve from expressions.</param>
    /// <returns>Recorded source-progress and displaced-path assertions.</returns>
    [Theory]
    [InlineData(0, 10, false)]
    [InlineData(8, 10, false)]
    [InlineData(8, -10, true)]
    public async Task GradientGapOffsetRecordingAsync(int gap, int offset, bool expressions)
    {
        string gapValue = expressions ? "[\"step\",[\"zoom\"]," + gap + ",1,0]" : gap.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string offsetValue = expressions ? "[\"case\",[\"has\",\"name\"]," + offset + ",0]" : offset.ToString(System.Globalization.CultureInfo.InvariantCulture);
        MapStyle style = MapLibreStyle.ParsePreparedGeoJsonLineMetrics(GradientDocument(",\"line-gap-width\":" + gapValue + ",\"line-offset\":" + offsetValue), "v1", "osm");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: GradientContent(new([0.2, 0.7, 0.8], 1)));
        StrokePathCommand2D[] copies = GradientStrokes(scene);

        // Gapped styles conservatively reserve wrapped worlds; inspect the central copy and every paint.
        Assert.Equal(gap > 0 ? 34 : 1, copies.Length);
        StrokePathCommand2D[] strokes = copies.Where(stroke => stroke.Path.Segments[0].P0.X == 0).ToArray();
        Assert.Equal(gap > 0 ? 2 : 1, strokes.Length);
        float side = gap > 0 ? (gap + 8) / 2f : 0;
        Assert.Equal(128 + offset - side, strokes[0].Path.Segments[0].P0.Y);
        if (gap > 0)
        {
            Assert.Equal(128 + offset + side, strokes[1].Path.Segments[0].P0.Y);
        }

        foreach (StrokePathCommand2D stroke in copies)
        {
            OpacityPaintNode2D alpha = Assert.IsType<OpacityPaintNode2D>(stroke.Paint.Root);
            PolylinePaintNode2D color = Assert.IsType<PolylinePaintNode2D>(alpha.Child);
            Assert.Equal(new double[] { 0.2, 0.7, 0.8 }, color.SourceProgress);
            Assert.Equal(0.5f, alpha.Opacity);
        }
    }

    /// <summary>Legacy numeric opacity uses the same typed stop/identity converter as ordinary paint, not a placeholder.</summary>
    /// <param name="policy">Legacy function.</param>
    /// <param name="expected">Resolved source opacity.</param>
    /// <returns>Recorded native opacity.</returns>
    [Theory]
    [InlineData("{\"stops\":[[0,0.25],[1,0.75]]}", 0.25f)]
    [InlineData("{\"type\":\"identity\",\"property\":\"missing\",\"default\":0.5}", 0.5f)]
    [InlineData("{\"type\":\"identity\",\"property\":\"name\",\"default\":0.5}", 0.5f)]
    [InlineData("{\"type\":\"categorical\",\"property\":\"name\",\"stops\":[[\"Road\",0.75]],\"default\":0.25}", 0.75f)]
    public async Task GradientLegacyOpacityAsync(string policy, float expected)
    {
        MapStyle style = MapLibreStyle.ParsePreparedGeoJsonLineMetrics(GradientDocument(opacity: policy), "v1", "osm");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: GradientContent(new([0, 0.5, 1], 1)));
        StrokePathCommand2D stroke = Assert.Single(GradientStrokes(scene));
        Assert.Equal(expected, Assert.IsType<OpacityPaintNode2D>(stroke.Paint.Root).Opacity);
    }

    /// <summary>Invalid geometry envelopes and legacy opacity results fail whole-record preflight before any writes.</summary>
    /// <param name="mode">Invalid combination.</param>
    /// <returns>Empty command list.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task GradientCombinationAtomicAsync(int mode)
    {
        string extra = mode == 0 ? ",\"line-offset\":[\"literal\",513]"
            : mode == 1 ? ",\"line-offset\":512,\"line-gap-width\":512" : ",\"line-gap-width\":8";
        string? opacity = mode == 2 ? "{\"type\":\"identity\",\"property\":\"missing\",\"default\":-1}" : null;
        string document = GradientDocument(extra, opacity);
        if (mode == 1)
        {
            document = document.Replace("[\"case\",[\"has\",\"name\"],8,4]", "500", StringComparison.Ordinal);
        }

        MapStyle style = MapLibreStyle.ParsePreparedGeoJsonLineMetrics(document, "v1", "osm");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: GradientContent(new([0, 0.5, 1], 1)));
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    private static StrokePathCommand2D[] GradientStrokes(Scene scene)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        scene.Map.Record(canvas);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var commands = (IReadOnlyList<DrawingCommand2D>)property.GetValue(canvas.End())!;
        return commands.OfType<StrokePathCommand2D>().ToArray();
    }
}
