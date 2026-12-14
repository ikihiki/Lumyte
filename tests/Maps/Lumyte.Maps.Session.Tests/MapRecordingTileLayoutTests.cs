using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Virtualization;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks the shared camera, source demand and command preparation layout.</summary>
public sealed partial class MapRecordingTests
{
    /// <summary>Finite and spatial sources use one normalized key per tile and adjacent columns across the date line.</summary>
    /// <param name="spatial">Whether the session admits arbitrary XYZ coordinates.</param>
    /// <returns>The layout, revision and prefetch checks.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TileLayoutFollowsAdmittedDemandAcrossDateLineAsync(bool spatial)
    {
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("layout-wrap", new Source(), [new Stage(false)], memory, new Runtime());
        var options = new MapSessionOptions { SelectVisibleTiles = true, VirtualizeDrawingContent = true, MaxPrefetchTiles = 1, MaxRetainedDrawingCpuBytes = 0 };
        await using MapSession map = spatial
            ? new(manager, new Tiles(2), Style(false), options)
            : new(manager, new Tiles(2), Style(false), options, [new(2, 3, 1), new(2, 3, 2), new(2, 0, 1), new(2, 0, 2), new(2, 1, 1), new(2, 1, 2)]);
        map.SetCamera(new(-180, 0, 2));
        map.SetViewport(new(128, 128));
        var ranges = new VirtualScrollRanges(1, 1, 3, 3);
        MapTileLayout pending = map.GetTileLayout(ranges);
        Assert.Equal(4, pending.VisibleCount);
        Assert.Empty(pending.Requests);
        await AdoptCountAsync(map, 5);

        MapTileLayout layout = map.GetTileLayout(ranges);
        Assert.Null(layout.Error);
        Assert.Equal(map.VisibleTiles.Count, layout.VisibleCount);
        Assert.Equal(1, map.VirtualPrefetchTiles);
        Assert.Equal(5, layout.Requests.Count);
        Assert.Equal(4, map.GetTileLayout(default).Requests.Count);
        Assert.All(layout.Requests.Take(4), request =>
        {
            Assert.True(request.Item.Bounds.Intersects(layout.View.Visible));
            Assert.Equal(request.Item.Key.X == 3 ? -1L : 0L, request.Column);
            using ResourceLease<MapTileContent>? pin = map.PinDrawingTile(request.Item.Key);
            Assert.NotNull(pin);
            Assert.Equal(unchecked((long)pin.Revision), request.Item.Revision);
        });
        Assert.False(layout.Requests[^1].Item.Bounds.Intersects(layout.View.Visible));
        map.SetViewport(default);
        Assert.Empty(map.GetTileLayout(ranges).Requests);
    }

    /// <summary>Fixed zoom content remains usable when a zoomed-out camera shows repeated worlds.</summary>
    /// <returns>The wrapped finite-set check.</returns>
    [Fact]
    public async Task TileLayoutReusesOneFixedZoomRequestAcrossWorldCopiesAsync()
    {
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("layout-fixed", new Source(), [new Stage(false)], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(0, 2), Style(false), new() { MaxRetainedDrawingCpuBytes = 0 }, [new(0, 0, 0)]);
        map.SetCamera(new(90, 0, 1));
        map.SetViewport(new(3072, 128));
        await AdoptCountAsync(map, 1);

        MapTileLayout layout = map.GetTileLayout(default);
        Assert.Equal(3, layout.View.Visible.Width);
        Assert.Equal(1, layout.VisibleCount);
        Assert.Equal(new MapTileId(0, 0, 0), Assert.Single(layout.Requests).Item.Key);
    }

    /// <summary>Only currently visible registered failures are surfaced to the tile renderer.</summary>
    /// <returns>The failure visibility and revision checks.</returns>
    [Fact]
    public async Task TileLayoutReportsSourceFailureOnlyInsideRegisteredAreaAsync()
    {
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("layout-failed", new Source(), [new FailedTileStage()], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(1), Style(false), new() { SelectVisibleTiles = true }, [new(1, 0, 0)]);
        map.SetCamera(new(-90, 66.51326044311186, 1));
        map.SetViewport(new(128, 128));
        ulong revision = map.DisplayRevision;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (map.Failures.Count == 0)
        {
            map.Advance();
            await Task.Delay(1, deadline.Token);
        }

        Assert.True(map.DisplayRevision > revision);
        MapTileLayout failed = map.GetTileLayout(default);
        Assert.Equal(1, failed.VisibleCount);
        Assert.Empty(failed.Requests);
        Assert.Same(Assert.Single(map.Failures), failed.Error);
        map.SetCamera(new(90, 66.51326044311186, 1));
        MapTileLayout outside = map.GetTileLayout(default);
        Assert.Equal(0, outside.VisibleCount);
        Assert.Null(outside.Error);
    }

    private sealed class FailedTileStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
            => ValueTask.FromException<MapTileContent>(new InvalidDataException("Missing tile."));

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
