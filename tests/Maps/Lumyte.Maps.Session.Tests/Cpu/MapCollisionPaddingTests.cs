using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Directional collision insets and strict bounded camera/feature policy preflight.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Scalar and CSS short arrays expand without changing immutable source snapshots.</summary>
    /// <param name="json">Scalar or literal padding expression.</param>
    /// <param name="top">Expected top.</param>
    /// <param name="right">Expected right.</param>
    /// <param name="bottom">Expected bottom.</param>
    /// <param name="left">Expected left.</param>
    [Theory]
    [InlineData("3", 3, 3, 3, 3)]
    [InlineData("[\"literal\",[1]]", 1, 1, 1, 1)]
    [InlineData("[\"literal\",[1,2]]", 1, 2, 1, 2)]
    [InlineData("[\"literal\",[1,2,3]]", 1, 2, 3, 2)]
    [InlineData("[\"literal\",[1,2,3,4]]", 1, 2, 3, 4)]
    public void CollisionPaddingSnapshots(string json, float top, float right, float bottom, float left)
    {
        var basis = new MapLabelStyle(new Dictionary<string, TextLayout2D>());
        MapLabelStyle expression = basis.WithCollisionPadding(MapStyleExpression.Parse(json));
        Assert.Equal(new Vector4(top, right, bottom, left), expression.ResolveCollisionPadding(0));
        Assert.Equal(new Vector4(2), basis.ResolveCollisionPadding(0));
        MapLabelStyle reset = expression.WithCollisionPadding(new Vector4(7, 6, 5, 4));
        Assert.Null(reset.CollisionPaddingExpression);
        Assert.Equal(new Vector4(7, 6, 5, 4), reset.ResolveCollisionPadding(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => reset.ResolveCollisionPadding(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => basis.WithCollisionPadding(new Vector4(513)));
        Assert.Throws<ArgumentOutOfRangeException>(() => basis.WithCollisionPadding(new Vector4(float.NaN)));
    }

    /// <summary>Malformed camera padding fails before any writes even without matching features.</summary>
    /// <param name="value">Invalid expression result.</param>
    /// <returns>Zero-write preflight proof.</returns>
    [Theory]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("\"2\"")]
    [InlineData("-1")]
    [InlineData("513")]
    [InlineData("[]")]
    [InlineData("[1,2,3,4,5]")]
    [InlineData("[1,null]")]
    public async Task InvalidCollisionPaddingAsync(string value)
    {
        var label = new MapLabelStyle(new Dictionary<string, TextLayout2D>());
        MapLabelStyle invalid = label.WithCollisionPadding(MapStyleExpression.Parse("[\"literal\"," + value + "]"));
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("absent", invalid)]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Feature directional padding affects complete point pairs and single icons without moving their ink.</summary>
    /// <param name="paired">Exercise paired acceptance rather than singleton recording.</param>
    /// <param name="right">Pad toward the next symbol rather than away from it.</param>
    /// <returns>Directional asymmetry, feature resolution and unchanged recorded transforms.</returns>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task FeatureCollisionPaddingAsync(bool paired, bool right)
    {
        string extra = paired ? ",\"text-field\":\"Cafe\",\"text-font\":[\"Test Font\"],\"text-padding\":0" : string.Empty;
        string padding = right ? "[\"case\",[\"==\",[\"id\"],1],[\"literal\",[0,20,0,0]],0]" : "[\"case\",[\"==\",[\"id\"],1],[\"literal\",[0,0,0,20]],0]";
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"marker\",\"icon-padding\":" + padding + extra + "}}]}";
        var catalog = new MapLibreTextCatalog(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]);
        MapStyle imported = MapLibreStyle.Parse(json, "schema", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, new Dictionary<string, MapLibreTextCatalog> { ["labels"] = catalog });
        var first = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], []);
        var second = new MapTileFeature(2, MapGeometryType.Point, [new([new(576, 512)], false)], []);
        var content = new MapTileContent([new("poi", 1024, [first, second])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray(), content: content);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D[] fills = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!).OfType<FillPathCommand2D>().ToArray();
        Assert.Equal((right ? 1 : 2) * (paired ? 2 : 1), fills.Length);
    }

    /// <summary>Feature padding is validated even if the selected catalog is empty or its display scale is zero.</summary>
    /// <param name="hidden">Use a zero display scale.</param>
    /// <returns>Feature-dependent whole-record rejection before background drawing.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FeaturePaddingPreflightAsync(bool hidden)
    {
        var icons = new Dictionary<string, TextLayout2D>();
        MapLabelStyle label = MapLabelStyle.Icons(icons, MapStyleExpression.Parse("\"missing\""), pointScale: hidden ? 0 : 1)
            .WithCollisionPadding(MapStyleExpression.Parse("[\"get\",\"padding\"]"));
        var point = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], []);
        var content = new MapTileContent([new("poi", 1024, [point])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", label)], content: content);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Source-edge avoidance uses directional padding without moving ink or applying opposite insets.</summary>
    /// <param name="right">Pad toward the nearby source boundary.</param>
    /// <param name="padding">Inset touching or crossing the source boundary.</param>
    /// <param name="expected">Expected visible ink count.</param>
    /// <returns>Asymmetric source ownership edge policy.</returns>
    [Theory]
    [InlineData(false, 8, 1)]
    [InlineData(true, 8, 1)]
    [InlineData(false, 12, 1)]
    [InlineData(true, 12, 0)]
    public async Task PaddingSourceEdgesAsync(bool right, float padding, int expected)
    {
        MapLabelStyle label = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, MapStyleExpression.Parse("\"marker\""))
            .WithCollisionPadding(right ? new Vector4(0, padding, 0, 0) : new Vector4(0, 0, 0, padding));
        var point = new MapTileFeature(1, MapGeometryType.Point, [new([new(992, 512)], false)], []);
        var content = new MapTileContent([new("poi", 1024, [point])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", label, new(avoidSymbolEdges: true))], content: content);
        scene.Map.SetViewport(new(512, 128));
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var commands = (IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!;
        Assert.Equal(expected, commands.OfType<FillPathCommand2D>().Count());
    }

    /// <summary>Text stays numeric and camera-only while icons permit directional feature expressions.</summary>
    [Fact]
    public void CollisionPaddingImportContracts()
    {
        string Json(string layout) => "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{" + layout + "}}]}";
        var icons = new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") };
        MapStyle imported = MapLibreStyle.Parse(Json("\"icon-image\":\"marker\",\"icon-padding\":[1,2,3]"), "schema", "v1", "osm", icons);
        Assert.Equal(new Vector4(1, 2, 3, 2), imported.Layers[0].Label!.ResolveCollisionPadding(0));
        Assert.Throws<InvalidOperationException>(() => MapLibreStyle.Parse(Json("\"icon-image\":\"marker\",\"icon-padding\":[1,2,3,4,5]"), "schema", "v1", "osm", icons));
        var catalog = new MapLibreTextCatalog(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]);
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = catalog };
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.Parse(Json("\"text-field\":\"Cafe\",\"text-font\":[\"Test Font\"],\"text-padding\":[\"get\",\"padding\"]"), "schema", "v1", "osm", icons, texts));
        Assert.Throws<InvalidOperationException>(() => MapLibreStyle.Parse(Json("\"text-field\":\"Cafe\",\"text-font\":[\"Test Font\"],\"text-padding\":[1,2]"), "schema", "v1", "osm", icons, texts));
    }
}
