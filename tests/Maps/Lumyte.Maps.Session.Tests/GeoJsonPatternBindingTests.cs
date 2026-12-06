using Lumyte.Graphics.Abstractions;
using Lumyte.Maps.Mvt;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Atomic prepared source/catalog binding and cumulative CPU capacity, with borrowed image lifetimes.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Prepared images and gradients share a real source schema without caller-side lowering.</summary>
    [Fact]
    public void GeoJsonPatternBundleSnapshotsAndCapacity()
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("{\"Road\":{\"x\":0,\"y\":0,\"width\":2,\"height\":2}}", 16, 16);
        var sprites = new Dictionary<string, MapPreparedSprite> { ["Road"] = new(new(view, sampler), manifest.Entries["Road"]) };
        string json = GeoJsonPatternDocument();
        var prepared = GeoJsonLineStylePreparation.CreateWithRasterIcons(json, "route", "patterns", "catalog-v1", new("patterns"), "credit", sprites);
        var plain = GeoJsonLineStylePreparation.Create(json.Replace("\"line-pattern\":\"Road\"", "\"line-color\":\"blue\"", StringComparison.Ordinal), "route", "patterns", "catalog-v1", new("plain"), "credit");
        Assert.True(prepared.PeakPreparationBytes > plain.PeakPreparationBytes);
        Assert.True(prepared.Style.Layers[0].HasLinePattern);
        Assert.NotNull(prepared.Style.Layers[1].LineGradient);
        Assert.Equal(prepared.Tiles.SchemaId, prepared.Style.SchemaId);
        Assert.Equal(prepared.Registration.LayerName, prepared.Style.Layers[0].SourceLayer);
        Assert.Equal(prepared.Style.Layers[0].SourceLayer, prepared.Style.Layers[1].SourceLayer);
        Assert.Throws<InvalidDataException>(() => GeoJsonLineStylePreparation.CreateWithRasterIcons(json, "route", "patterns", "catalog-v1", new("tight", maxReservationBytesPerTile: prepared.PeakPreparationBytes - 1), "credit", sprites));
        sprites.Clear();
        Assert.True(prepared.Style.Layers[0].HasLinePattern);
        Assert.False(texture.Disposed);
    }

    /// <summary>Invalid catalog/source/style and cancellation return no partial result or resource adoption.</summary>
    /// <param name="mode">Failure injected before exposing the prepared bundle.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void GeoJsonPatternBundleAtomicFailures(int mode)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("{\"Road\":{\"x\":0,\"y\":0,\"width\":2,\"height\":2}}", 16, 16);
        var sprite = new MapPreparedSprite(new(view, sampler), manifest.Entries["Road"]);
        var sprites = new Dictionary<string, MapPreparedSprite> { ["Road"] = sprite };
        string json = GeoJsonPatternDocument();
        using var stop = new CancellationTokenSource();
        switch (mode)
        {
            case 0:
                sprites["bad"] = null!;
                break;
            case 1:
                sprites[new string('x', 514)] = sprite;
                break;
            case 2:
                stop.Cancel();
                break;
            case 3:
                json = json.Replace("\"LineString\"", "\"Point\"", StringComparison.Ordinal);
                break;
            default:
                json = json.Replace("\"line-pattern\":\"Road\"", "\"line-pattern\":\"Road\",\"line-dasharray\":[1,1]", StringComparison.Ordinal);
                break;
        }

        Assert.NotNull(Xunit.Record.Exception(() => GeoJsonLineStylePreparation.CreateWithRasterIcons(json, "route", "patterns", "v1", new("patterns"), "credit", sprites, stop.Token)));
        Assert.False(texture.Disposed);
    }

    private static string GeoJsonPatternDocument() => """
        {"version":8,"sources":{"route":{"type":"geojson","lineMetrics":true,"data":{"type":"FeatureCollection","features":[{"type":"Feature","properties":{"name":"Road"},"geometry":{"type":"LineString","coordinates":[[-45,0],[0,0],[45,0]]}}]}}},"layers":[{"id":"pattern","type":"line","source":"route","paint":{"line-pattern":"Road","line-width":8}},{"id":"gradient","type":"line","source":"route","paint":{"line-gradient":["literal","red"]}}]}
        """;
}
