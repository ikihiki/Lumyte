using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Owned shaped-outline distance generation retains layout anchors and budgets before GPU allocation.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Automatic glyph positions retain advance/ink anchors while padded resource quads remain separately bounded.</summary>
    [Fact]
    public void OwnedDistanceCatalogBinding()
    {
        var outlines = new MapLibreTextCatalog(new Dictionary<string, TextLayout2D> { ["AB"] = Layout("AB", 2) }, ["Test Font"]);
        var options = new MapTextDistanceAtlasOptions(128, 64, maxFieldDimension: 128);
        var atlas = MapLibreTextDistanceAtlas.Prepare(outlines, options);
        Assert.Equal(2, atlas.FieldCount);
        Assert.Equal(0.5f, atlas.Encoding.Contour);
        Assert.Equal(3, atlas.Encoding.HaloPadding);
        Assert.Contains(atlas.Pixels.Where((_, index) => index % 4 == 3), value => value > 128);
        using var texture = new RasterTexture { Width = 128, Height = 64 };
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var sprites = atlas.Manifest.Entries.ToDictionary(entry => entry.Key, entry => MapPreparedSprite.CreateSdf(new(view, sampler), entry.Value, atlas.Encoding), StringComparer.Ordinal);
        MapLibreTextCatalog catalog = atlas.Bind(sprites);
        Assert.Equal(outlines.Layouts["AB"].Bounds, catalog.Layouts["AB"].Bounds);
        Assert.Equal(outlines.Layouts["AB"].AdvanceBounds, catalog.Layouts["AB"].AdvanceBounds);
        Assert.Equal(outlines.Fonts, catalog.Fonts);
        Assert.Throws<NotSupportedException>(() => MapLibreTextDistanceAtlas.Prepare(catalog, options));
        Assert.Throws<ArgumentException>(() => atlas.Bind(new Dictionary<string, MapPreparedSprite>()));
        var namespaced = sprites.ToDictionary(entry => "text:" + entry.Key, entry => entry.Value, StringComparer.Ordinal);
        Assert.Single(atlas.Bind(namespaced, "text:").Layouts);
        Assert.Throws<InvalidOperationException>(() => atlas.Bind(sprites, maxSnapshotBytes: 1));
        Assert.Equal(atlas.PreparationBytes, MapLibreTextDistanceAtlas.Prepare(outlines, new(128, 64, maxFieldDimension: 128, maxPreparationBytes: atlas.PreparationBytes)).PreparationBytes);
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDistanceAtlas.Prepare(outlines, new(128, 64, maxFieldDimension: 128, maxPreparationBytes: atlas.PreparationBytes - 1)));
    }

    /// <summary>Whole-batch binding admission precedes resource lookup and supports atomic retry after failure.</summary>
    [Fact]
    public void OwnedDistanceBindingBatchAdmission()
    {
        var outlines = new MapLibreTextCatalog(
            new Dictionary<string, TextLayout2D>
            {
                ["A"] = Layout("A", 1),
                ["B"] = Layout("B", 1),
            },
            ["Test Font"]);
        var atlas = MapLibreTextDistanceAtlas.Prepare(outlines, new(128, 64));
        var missing = new Dictionary<string, MapPreparedSprite>();
        Assert.Throws<InvalidOperationException>(() => atlas.Bind(missing, maxSnapshotBytes: 24000));
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();
        Assert.Throws<OperationCanceledException>(() => atlas.Bind(missing, cancellationToken: stopped.Token));
        Assert.Throws<ArgumentException>(() => atlas.Bind(missing));
        using var texture = new RasterTexture { Width = 128, Height = 64 };
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var sprites = atlas.Manifest.Entries.ToDictionary(entry => entry.Key, entry => MapPreparedSprite.CreateSdf(new(view, sampler), entry.Value, atlas.Encoding), StringComparer.Ordinal);
        Assert.Equal(2, atlas.Bind(sprites).Layouts.Count);
        Assert.Equal(2, atlas.Bind(sprites).Layouts.Count);
    }

    /// <summary>Font metadata participates in whole-batch admission before any borrowed field lookup.</summary>
    [Fact]
    public void OwnedDistanceBindingFontAdmission()
    {
        var outlines = new MapLibreTextCatalog(
            new Dictionary<string, TextLayout2D> { ["A"] = Layout("A", 1) },
            [new string('F', 16384)]);
        var atlas = MapLibreTextDistanceAtlas.Prepare(outlines, new(128, 64));
        var missing = new Dictionary<string, MapPreparedSprite>();
        Assert.Throws<InvalidOperationException>(() => atlas.Bind(missing, maxSnapshotBytes: 24000));
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();
        Assert.Throws<OperationCanceledException>(() => atlas.Bind(missing, cancellationToken: stopped.Token));
        using var texture = new RasterTexture { Width = 128, Height = 64 };
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var sprites = atlas.Manifest.Entries.ToDictionary(entry => entry.Key, entry => MapPreparedSprite.CreateSdf(new(view, sampler), entry.Value, atlas.Encoding), StringComparer.Ordinal);
        Assert.Equal(outlines.Fonts, atlas.Bind(sprites).Fonts);
        Assert.Equal(outlines.Fonts, atlas.Bind(sprites).Fonts);
    }

    /// <summary>Generator dimensions, source geometry capacities, profile identities and cancellation reject explicitly.</summary>
    [Fact]
    public void OwnedDistancePreparationGuards()
    {
        var outlines = new MapLibreTextCatalog(new Dictionary<string, TextLayout2D> { ["AB"] = Layout("AB", 2) }, ["Test Font"]);
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDistanceAtlas.Prepare(outlines, new(8, 8)));
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDistanceAtlas.Prepare(outlines, new(128, 64, maxFieldDimension: 8)));
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDistanceAtlas.Prepare(outlines, new(4096, 4096, maxPreparationBytes: 1024)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapTextDistanceAtlasOptions(128, 64, pixelsPerUnit: float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapTextDistanceAtlasOptions(128, 64, distanceRange: 257));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapLibreTextDistanceAtlas.Prepare(outlines, new(128, 64), stop.Token));
    }

    /// <summary>Optional declared ink rectangles preserve anchoring while padding remains available for native field sampling.</summary>
    [Fact]
    public void VerifiedGlyphInkBounds()
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        (MapPreparedSprite field, _) = GlyphRunSprites(new(view, sampler));
        var run = MapPreparedGlyphRun.Prepare("AB", [new(field, new(-2, -2), new Rect2D(0, 0, 4, 4))], new(0, 0, 4, 4), new(0, 0, 8, 4));
        Assert.Equal(new Rect2D(0, 0, 4, 4), run.Bounds);
        Assert.Equal(new Rect2D(-2, -2, 8, 8), run.PaddedBounds);
        Assert.Throws<ArgumentException>(() => MapPreparedGlyphRun.Prepare("AB", [new(field, new(-2, -2), new Rect2D(4, 4, 4, 4))], run.Bounds, run.AdvanceBounds));
    }
}
