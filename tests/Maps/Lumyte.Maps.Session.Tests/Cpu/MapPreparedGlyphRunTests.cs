using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Positioned glyph field preservation through text styling and bounded native placement.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Literal/camera text styling preserves source masks, local glyph origins and independent alpha effects.</summary>
    /// <param name="zoom">Camera scale state.</param>
    /// <param name="line">Use curved line-center placement instead of a point.</param>
    /// <returns>Native field nodes, source regions and local path coordinates.</returns>
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public async Task PreparedGlyphTextRecordingAsync(int zoom, bool line)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        (MapPreparedSprite first, MapPreparedSprite second) = GlyphRunSprites(new(view, sampler));
        var positions = new List<MapPreparedGlyphPlacement> { new(first, new(-4, -3)), new(second, new(8, -3)) };
        var run = MapPreparedGlyphRun.Prepare("AB", positions, new(-4, -3, 20, 8), new(0, -3, 24, 8));
        var runs = new Dictionary<string, MapPreparedGlyphRun> { ["AB"] = run };
        var fonts = new List<string> { "Test Font" };
        var catalog = MapLibreTextCatalog.FromGlyphRuns(runs, fonts);
        positions.Clear();
        runs.Clear();
        fonts.Clear();
        string json = GlyphRunJson(line, "[\"step\",[\"zoom\"],16,1,32]", "0", "0.25");
        MapStyle imported = MapLibreStyle.Parse(json, "schema", "v1", "osm", null, new Dictionary<string, MapLibreTextCatalog> { ["labels"] = catalog });
        var feature = new MapTileFeature(1, line ? MapGeometryType.LineString : MapGeometryType.Point, [line ? new([new(256, 512), new(768, 512)], false) : new([new(512, 512)], false)], [new("name", "AB")]);
        var content = new MapTileContent([new("poi", 1024, [feature])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray(), content: content);
        scene.Map.SetCamera(new(0, 0, zoom));
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D[] commands = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).OfType<FillPathCommand2D>().ToArray();
        Assert.Equal(4, commands.Length);
        for (int index = 0; index < commands.Length; index++)
        {
            DistanceFieldPaintNode2D node = Assert.IsType<DistanceFieldPaintNode2D>(commands[index].Paint.Root);
            Assert.Equal(index % 2 == 0 ? first.Entry.Region : second.Entry.Region, node.Pattern.Source);
            Assert.Same(view, node.Pattern.View);
            Assert.Equal(Vector2.Zero, commands[index].Path.Segments[0].P0);
            Assert.Equal(0.5f, Assert.IsType<SolidPaintNode2D>(node.Child).Color.A);
            Assert.Equal(index < 2 ? 0.75f - (0.625f / (1 << zoom) / 8) : 0.75f, node.Contour);
        }

        Assert.Equal(new Rect2D(-4, -3, 20, 8), run.Bounds);
        Assert.Equal(2, run.GlyphCount);
    }

    /// <summary>Run/catalog preparation limits fail without retaining caller containers or guessing glyph positions.</summary>
    [Fact]
    public void GlyphRunPreparationGuards()
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        (MapPreparedSprite field, _) = GlyphRunSprites(new(view, sampler));
        var run = MapPreparedGlyphRun.Prepare("AB", [new(field, Vector2.Zero)], new(0, 0, 8, 8), new(0, 0, 16, 8));
        Assert.Equal(run.PreparationBytes, MapPreparedGlyphRun.Prepare("AB", [new(field, Vector2.Zero)], run.Bounds, run.AdvanceBounds, maxPreparationBytes: run.PreparationBytes).PreparationBytes);
        Assert.Throws<InvalidOperationException>(() => MapPreparedGlyphRun.Prepare("AB", [new(field, Vector2.Zero)], run.Bounds, run.AdvanceBounds, maxPreparationBytes: run.PreparationBytes - 1));
        Assert.Throws<ArgumentException>(() => MapPreparedGlyphRun.Prepare("AB", [new(field, new(1, 0))], run.Bounds, run.AdvanceBounds));
        Assert.Throws<ArgumentException>(() => MapPreparedGlyphRun.Prepare("AB", [new(field, new(float.NaN, 0))], run.Bounds, run.AdvanceBounds));
        Assert.Throws<ArgumentException>(() => MapPreparedGlyphRun.Prepare("AB", [], new(-65536, 0, 131072, 8), run.AdvanceBounds));
        Assert.Throws<NotSupportedException>(() => MapPreparedGlyphRun.Prepare("AB", Enumerable.Repeat(new MapPreparedGlyphPlacement(field, Vector2.Zero), 4097), run.Bounds, run.AdvanceBounds));
        var runs = new Dictionary<string, MapPreparedGlyphRun> { ["AB"] = run };
        Assert.Throws<InvalidOperationException>(() => MapLibreTextCatalog.FromGlyphRuns(runs, ["Test Font"], maxSnapshotBytes: 1));
        Assert.Throws<ArgumentException>(() => MapLibreTextCatalog.FromGlyphRuns(new Dictionary<string, MapPreparedGlyphRun> { ["wrong"] = run }, ["Test Font"]));
        var bitmapManifest = MapLibreSpriteManifest.Parse("{\"bitmap\":{\"x\":0,\"y\":0,\"width\":8,\"height\":8}}", 16, 16);
        var bitmap = new MapPreparedSprite(new(view, sampler), bitmapManifest.Entries["bitmap"]);
        Assert.Throws<NotSupportedException>(() => MapPreparedGlyphRun.Prepare("AB", [new(bitmap, Vector2.Zero)], run.Bounds, run.AdvanceBounds));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapPreparedGlyphRun.Prepare("AB", [], run.Bounds, run.AdvanceBounds, cancellationToken: stop.Token));
        Assert.Throws<OperationCanceledException>(() => MapLibreTextCatalog.FromGlyphRuns(runs, ["Test Font"], cancellationToken: stop.Token));
    }

    /// <summary>Source padding and recording capacity reject before any background or glyph command is written.</summary>
    /// <param name="budget">Fail the CPU reservation instead of the field's declared padding.</param>
    /// <returns>Whole-record zero-write validation.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GlyphRunPreflightAsync(bool budget)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        (MapPreparedSprite field, _) = GlyphRunSprites(new(view, sampler));
        var run = MapPreparedGlyphRun.Prepare("Cafe", [new(field, Vector2.Zero)], new(0, 0, 8, 8), new(0, 0, 8, 8));
        var catalog = MapLibreTextCatalog.FromGlyphRuns(new Dictionary<string, MapPreparedGlyphRun> { ["Cafe"] = run }, ["Test Font"]);
        string json = GlyphRunJson(false, "16", "0", budget ? "0.25" : "3");
        MapStyle imported = MapLibreStyle.Parse(json, "schema", "v1", "osm", null, new Dictionary<string, MapLibreTextCatalog> { ["labels"] = catalog });
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray(), budget ? new() { MaxRecordingCpuBytes = 1024 } : null);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    private static (MapPreparedSprite First, MapPreparedSprite Second) GlyphRunSprites(Image2D image)
    {
        var manifest = MapLibreSpriteManifest.Parse("{\"a\":{\"x\":0,\"y\":0,\"width\":8,\"height\":8,\"sdf\":true},\"b\":{\"x\":8,\"y\":0,\"width\":8,\"height\":8,\"sdf\":true}}", 16, 16);
        return (MapPreparedSprite.CreateSdf(image, manifest.Entries["a"], new(8, 0.75f, 2)), MapPreparedSprite.CreateSdf(image, manifest.Entries["b"], new(8, 0.75f, 2)));
    }

    private static string GlyphRunJson(bool line, string size, string rotation, string blur)
        => "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"text-field\":[\"get\",\"name\"],\"text-font\":[\"Test Font\"],\"text-size\":" + size + ",\"text-rotate\":" + rotation + ",\"symbol-placement\":\"" + (line ? "line-center" : "point") + "\"},\"paint\":{\"text-color\":\"#00ff00\",\"text-opacity\":0.5,\"text-halo-color\":\"blue\",\"text-halo-width\":0.5,\"text-halo-blur\":" + blur + "}}]}";
}
