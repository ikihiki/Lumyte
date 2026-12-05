using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Sprite atlas metadata preparation, immutable layout ranges and capacity boundaries.</summary>
public sealed class SpriteManifestTests
{
    /// <summary>Regions, pixel ratio and stretch/content layout survive parsing without retaining JSON.</summary>
    [Fact]
    public void MetadataAndImmutability()
    {
        var manifest = MapLibreSpriteManifest.Parse("""{"shield":{"x":4,"y":8,"width":32,"height":16,"pixelRatio":2,"sdf":true,"content":[2,1,30,15],"stretchX":[[2,6],[20,30]],"stretchY":[[1,15]]},"Shield":{"x":0,"y":0,"width":1,"height":1}}""", 64, 64);
        Assert.Equal(2, manifest.Entries.Count);
        MapLibreSpriteEntry entry = manifest.Entries["shield"];
        Assert.Equal(16, entry.LogicalWidth);
        Assert.Equal(8, entry.LogicalHeight);
        Assert.Equal(4, entry.Region.X);
        Assert.Equal(28, entry.Content.Width);
        Assert.True(entry.IsSdf);
        Assert.Equal(new MapLibreSpriteStretch(20, 30), entry.StretchX[1]);
        Assert.Equal(16384, manifest.RequiredRgbaBytes);
        Assert.True(manifest.EstimatedMetadataBytes > 512);
        Assert.Throws<NotSupportedException>(() => ((IList<MapLibreSpriteStretch>)entry.StretchX).Add(new(0, 1)));
        Assert.Throws<NotSupportedException>(() => ((IDictionary<string, MapLibreSpriteEntry>)manifest.Entries).Clear());
        Assert.Equal(1, manifest.Entries["Shield"].PixelRatio);
    }

    /// <summary>Malformed image geometry and unsupported metadata fail before atlas allocation.</summary>
    /// <param name="entry">Invalid sprite description.</param>
    [Theory]
    [InlineData("""{"x":0,"y":0,"width":65,"height":1}""")]
    [InlineData("""{"x":-1,"y":0,"width":1,"height":1}""")]
    [InlineData("""{"x":2147483647,"y":0,"width":2147483647,"height":1}""")]
    [InlineData("""{"x":0,"y":0,"width":1,"height":1,"pixelRatio":0}""")]
    [InlineData("""{"x":0,"y":0,"width":1,"height":1,"pixelRatio":1e-300}""")]
    [InlineData("""{"x":0,"y":0,"width":1,"height":1,"content":[0,0,2,2]}""")]
    [InlineData("""{"x":0,"y":0,"width":4,"height":4,"stretchX":[[1,3],[2,4]]}""")]
    [InlineData("""{"x":0,"y":0,"width":4,"height":4,"stretchY":[[0,5]]}""")]
    public void InvalidRegions(string entry) => Assert.Throws<ArgumentException>(() => MapLibreSpriteManifest.Parse("{\"icon\":" + entry + "}", 64, 64));

    /// <summary>Metadata/image/entry capacities and cancellation bound preparation separately.</summary>
    [Fact]
    public void LimitsAndCancellation()
    {
        const string Entry = """{"x":0,"y":0,"width":1,"height":1}""";
        Assert.Throws<ArgumentException>(() => MapLibreSpriteManifest.Parse("{}", 16384, 16384));
        Assert.Throws<InvalidOperationException>(() => MapLibreSpriteManifest.Parse("{\"a\":" + Entry + "}", 64, 64, maxMetadataBytes: 512));
        Assert.Throws<ArgumentException>(() => MapLibreSpriteManifest.Parse("{\"a\":" + Entry + ",\"a\":" + Entry + "}", 64, 64));
        string entries = string.Join(",", Enumerable.Range(0, 4097).Select(i => "\"i" + i + "\":" + Entry));
        Assert.Throws<ArgumentException>(() => MapLibreSpriteManifest.Parse("{" + entries + "}", 64, 64));
        Assert.Throws<NotSupportedException>(() => MapLibreSpriteManifest.Parse("""{"a":{"x":0,"y":0,"width":1,"height":1,"unknown":true}}""", 64, 64));
        string stretches = string.Join(",", Enumerable.Repeat("[0,1]", 257));
        Assert.Throws<ArgumentException>(() => MapLibreSpriteManifest.Parse("{\"a\":{\"x\":0,\"y\":0,\"width\":1,\"height\":1,\"stretchX\":[" + stretches + "]}}", 64, 64));
        Assert.Throws<NotSupportedException>(() => MapLibreSpriteManifest.Parse("""{"a":{"x":0,"x":0,"y":0,"width":1,"height":1}}""", 64, 64));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapLibreSpriteManifest.Parse("{}", 64, 64, cancellationToken: stop.Token));
    }
}
