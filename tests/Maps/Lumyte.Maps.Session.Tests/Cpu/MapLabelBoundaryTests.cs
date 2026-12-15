using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Viewport label margins and projection-independent half-open ownership.</summary>
public sealed partial class MapLabelBoundaryTests
{
    /// <summary>Style replacement invalidates labels atomically and rejects incompatible schemas.</summary>
    /// <returns>The actual adopted-tile style-switch assertions.</returns>
    [Fact]
    public async Task StyleReplacementUpdatesLabelsWithoutReloadingAsync()
    {
        await using LabelBoundaryScene scene = await LabelBoundaryScene.CreateAsync(0, new(512, 512));
        scene.Map.SetCamera(new(-90, -66.51326044311186, 1));
        _ = scene.Record();
        Assert.Equal(1, scene.Map.LastRecordedLabels);
        int adopted = scene.Map.PublishedTiles;
        ulong revision = scene.Map.DisplayRevision;
        var empty = new MapStyle("boundary", "empty", new(1, 1, 1, 1), []);
        scene.Map.SetStyle(empty);
        Assert.True(scene.Map.DisplayRevision > revision);
        Assert.Equal(1, scene.Record().Count);
        Assert.Equal(0, scene.Map.LastRecordedLabels);
        Assert.Equal(adopted, scene.Map.PublishedTiles);
        revision = scene.Map.DisplayRevision;
        scene.Map.SetStyle(empty);
        Assert.Equal(revision, scene.Map.DisplayRevision);
        Assert.Throws<ArgumentException>(() => scene.Map.SetStyle(new("wrong", "v1", new(1, 1, 1, 1), [])));
        Assert.Equal(revision, scene.Map.DisplayRevision);
        scene.Map.BeginStop();
        Assert.Throws<InvalidOperationException>(() => scene.Map.SetStyle(empty));
    }

    /// <summary>Fixed, finite and spatial modes retain ink extending from an offscreen owner.</summary>
    /// <param name="mode">Fixed, finite or spatial selection.</param>
    /// <returns>The panning assertions.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task OffscreenOwnerLabelRemainsVisibleAsync(int mode)
    {
        await using LabelBoundaryScene scene = await LabelBoundaryScene.CreateAsync(mode, new(1000, 512));
        Assert.Equal(2, scene.Record().Count);
        scene.Map.SetCamera(new(105, -66.51326044311186, 1));
        Assert.Equal(1, scene.Record().Count);
        scene.Map.SetCamera(new(90, -66.51326044311186, 1));
        Assert.Equal(2, scene.Record().Count);
    }

    /// <summary>Left/top are included and right/bottom/buffer points excluded before projection.</summary>
    /// <param name="x">Source X.</param>
    /// <param name="y">Source Y.</param>
    /// <param name="expected">Expected draw commands.</param>
    /// <returns>The source-domain assertions.</returns>
    [Theory]
    [InlineData(0, 512, 2)]
    [InlineData(512, 0, 2)]
    [InlineData(1024, 512, 1)]
    [InlineData(512, 1024, 1)]
    [InlineData(-1, 512, 1)]
    public async Task HalfOpenSourceOwnershipAsync(int x, int y, int expected)
    {
        await using LabelBoundaryScene scene = await LabelBoundaryScene.CreateAsync(0, new(x, y), offset: new(-8, -8));
        scene.Map.SetViewport(new(512, 512));
        scene.Map.SetCamera(new(-90, -66.51326044311186, 1));
        Assert.Equal(expected, scene.Record().Count);
    }

    /// <summary>The reported wrapped fractional-zoom corner is included for child and ancestor sources.</summary>
    /// <param name="parent">Whether the source is an ancestor fallback.</param>
    /// <returns>The precision regression assertions.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WrappedFractionalCornerAsync(bool parent)
    {
        await using LabelBoundaryScene scene = await LabelBoundaryScene.CreateAsync(parent ? 3 : 0, parent ? new(0, 512) : new(0, 0));
        scene.Map.SetCamera(new(179.9, 0, 1.123));
        for (int i = 0; i < 8; i++)
        {
            scene.Map.Advance();
        }

        Assert.Equal(2, scene.Record().Count);
    }

    /// <summary>Margin-expanded demand still uses MaxPendingTiles rather than unbounded neighbor enumeration.</summary>
    /// <returns>The admission assertion.</returns>
    [Fact]
    public async Task MarginDemandIsBoundedAsync()
    {
        await using LabelBoundaryScene scene = await LabelBoundaryScene.CreateAsync(2, new(1000, 512), overflow: true);
        Assert.True(scene.Map.IsDemandOverflow);
        Assert.Equal(1, scene.Record().Count);
    }
}
