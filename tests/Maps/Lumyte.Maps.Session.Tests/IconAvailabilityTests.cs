using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Prepared vector/raster icon selectors share bounded availability, optional-member and prewrite contracts.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Image fallback and legacy names select copied vector snapshots at current camera zoom.</summary>
    /// <param name="selector">Explicit image or legacy string policy.</param>
    /// <param name="glyphs">Expected selected vector geometry count.</param>
    /// <returns>Recorded native vector geometry rather than a fabricated image resource.</returns>
    [Theory]
    [InlineData("[\"coalesce\",[\"image\",[\"get\",\"kind\"]],[\"image\",\"Road\"]]", 1)]
    [InlineData("[\"coalesce\",[\"image\",\"absent\"],[\"image\",\"Other\"]]", 2)]
    [InlineData("[\"coalesce\",[\"image\",\"absent\"],[\"image\",\"also-absent\"]]", 0)]
    [InlineData("[\"image\",\"\"]", 0)]
    [InlineData("{\"type\":\"identity\",\"property\":\"missing\",\"default\":\"Road\"}", 1)]
    [InlineData("{\"type\":\"categorical\",\"property\":\"kind\",\"stops\":[[\"missing\",\"Other\"]]}", 2)]
    [InlineData("{\"property\":\"rank\",\"stops\":[[0,\"Road\"],[3,\"Other\"]]}", 1)]
    public async Task IconAvailabilitySelectionAsync(string selector, int glyphs)
    {
        var icons = new Dictionary<string, TextLayout2D> { ["Road"] = Layout("Road"), ["Other"] = Layout("Other", 2) };
        MapStyle imported = MapLibreStyle.Parse(AvailableIconDocument(selector), "schema", "v1", "osm", icons);
        icons.Clear();
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray(), content: AvailableIconContent());
        Assert.Equal(glyphs, AvailableIconCommands(scene).OfType<FillPathCommand2D>().Count());
    }

    /// <summary>Unlike the pattern integer-zoom policy, icon selection preserves the current symbol camera context.</summary>
    /// <returns>Distinct selected snapshot sizes on both sides of a fractional zoom threshold.</returns>
    [Fact]
    public async Task IconAvailabilityCameraAsync()
    {
        var icons = new Dictionary<string, TextLayout2D> { ["Road"] = Layout("Road"), ["Other"] = Layout("Other", 2) };
        const string Selector = "[\"coalesce\",[\"image\",[\"case\",[\">\",[\"zoom\"],1.25],\"Other\",\"absent\"]],[\"image\",\"Road\"]]";
        MapStyle imported = MapLibreStyle.Parse(AvailableIconDocument(Selector), "schema", "v1", "osm", icons);
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray(), content: AvailableIconContent());
        scene.Map.SetCamera(new(0, 0, 1));
        Assert.Single(AvailableIconCommands(scene).OfType<FillPathCommand2D>());
        scene.Map.SetCamera(new(0, 0, 1.5));
        Assert.Equal(2, AvailableIconCommands(scene).OfType<FillPathCommand2D>().Count());
    }

    /// <summary>Unavailable resolved icons obey paired point optional-member gates, not a fabricated zero-area icon.</summary>
    /// <param name="optional">Whether text may remain without an icon.</param>
    /// <returns>Only the explicitly permitted prepared text survives.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IconAvailabilityPointPairAsync(bool optional)
    {
        var icons = new Dictionary<string, TextLayout2D> { ["Road"] = Layout("Road") };
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Main"] = Layout("Main") }, ["Test Font"]) };
        string extra = ",\"icon-optional\":" + (optional ? "true" : "false") + ",\"text-field\":\"Main\",\"text-font\":[\"Test Font\"]";
        MapStyle imported = MapLibreStyle.Parse(AvailableIconDocument("[\"image\",\"absent\"]", extra), "schema", "v1", "osm", icons, texts);
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray(), content: AvailableIconContent());
        Assert.Equal(optional ? 1 : 0, AvailableIconCommands(scene).OfType<FillPathCommand2D>().Count());
    }

    /// <summary>Bad later names and selector reservations for multiple points reject before any canvas writes.</summary>
    /// <param name="mode">Invalid data or capacity contract.</param>
    /// <returns>An empty drawing list even after an earlier valid feature.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task IconAvailabilityAtomicAsync(int mode)
    {
        var icons = new Dictionary<string, TextLayout2D> { ["Road"] = Layout("Road") };
        string selector = mode == 2 ? "[\"coalesce\"," + string.Join(",", Enumerable.Range(0, 65).Select(index => "[\"image\",\"absent" + index + "\"]")) + "]" : "[\"image\",[\"get\",\"kind\"]]";
        MapStyle imported = MapLibreStyle.Parse(AvailableIconDocument(selector), "schema", "v1", "osm", icons);
        MapTileContent content = AvailableIconContent();
        MapTileFeature good = content.Layers[0].Features[0] with { Attributes = [new("kind", "Road")] };
        MapTileFeature bad = good with { Attributes = [new("kind", 2)] };
        if (mode == 1)
        {
            good = good with { Paths = [new([new(512, 512), new(520, 512), new(528, 512)], false)] };
        }

        content = content with { Layers = [new("poi", 1024, mode == 0 ? [good, bad] : [good])] };
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray(), mode == 1 ? new() { MaxRecordingCpuBytes = 32768 } : null, content: content);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    private static MapTileContent AvailableIconContent() => new([new("poi", 1024, [new(1, MapGeometryType.Point, [new([new(512, 512)], false)], [new("kind", "missing"), new("rank", 2)])])], "v1", 65536, 65536);

    private static string AvailableIconDocument(string selector, string extra = "") => "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":" + selector + extra + "}}]}";

    private static IReadOnlyList<DrawingCommand2D> AvailableIconCommands(Scene scene)
    {
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        return (IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!;
    }
}
