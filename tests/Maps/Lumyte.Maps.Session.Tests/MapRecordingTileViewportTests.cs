using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks session-driven tile drawing with deterministic frame admission and in-memory textures.</summary>
public sealed partial class MapRecordingTests
{
    /// <summary>Reuses the same geometry texture under a label overlay until a style change.</summary>
    /// <param name="labelsLast">Whether painter order allows the split.</param>
    /// <returns>The identity, retention and retirement checks.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TileViewportSeparatesOnlyTrailingLabelsAsync(bool labelsLast)
    {
        var path = new PathBuilder2D();
        path.MoveTo(Vector2.Zero);
        path.LineTo(new(8, 0));
        path.LineTo(new(8, 8));
        path.Close();
        var outline = new TextGeometry2D(path.Build(), PaintGraph2D.Solid(new(1, 1, 1, 1)));
        var source = new MapTileLabelSource((_, name) => TextLayout2D.FromDrawings(name, new(0, 0, 8, 8), new(0, 0, 8, 8), 1, [outline]));
        var water = new MapStyleLayer("water", new(0, 0, 1, 1));
        var labels = MapStyleLayer.Labels("poi", MapLabelStyle.ForTile(source));
        var style = new MapStyle("recording", "split", new(0, 0, 0, 1), labelsLast ? [water, labels] : [labels, water]);
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("tile-split", new Source(), [new Stage(false)], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(0), style, new() { SelectVisibleTiles = true }, [new(0, 0, 0)]);
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device);
        await using MapTileViewport viewport = map.CreateTileViewport(text, new TileRasterizer(device), new() { SeparateInitialLabels = true });
        map.SetViewport(new(128, 128));
        MapTileFrame first = await PumpTilesAsync(map, viewport, frame => frame.ReadyCount > 0);
        Assert.Equal(labelsLast, first.IsPreview);
        IGraphicsTexture original = Assert.Single(first.Images.ToArray()).Image;
        MapTileFrame ready = await PumpTilesAsync(map, viewport);
        Assert.Equal(2, ready.Labels);
        Assert.Equal(labelsLast ? 1 : 0, ready.ReusedGeometryCount);
        Assert.Equal(labelsLast ? 2 : 1, ready.Images.Length);
        Assert.Same(original, ready.Images.Span[0].Image);
        Assert.Equal(ready.Images.Length * 512L * 512 * 4, ready.ImageBytes);
        if (labelsLast)
        {
            Assert.NotSame(original, ready.Images.Span[1].Image);
        }

        map.SetStyle(Style(false));
        MapTileFrame changed = await PumpTilesAsync(map, viewport);
        Assert.Equal(0, changed.ReusedGeometryCount);
        Assert.Single(changed.Images.ToArray());
        viewport.ReleaseRetired();
        Assert.Throws<ObjectDisposedException>(() => original.GetMipSize(0));
    }

    /// <summary>Transparent map tiles cannot safely cover a preview image.</summary>
    /// <returns>The direct presentation check.</returns>
    [Fact]
    public async Task TileViewportSkipsPreviewForTransparentMapsAsync()
    {
        var source = new MapTileLabelSource((_, _) => throw new InvalidOperationException());
        var style = new MapStyle("recording", "transparent", new(0, 0, 0, 0), [new("water", new(0, 0, 1, 1)), MapStyleLayer.Labels("absent", MapLabelStyle.ForTile(source))]);
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("tile-transparent", new Source(), [new Stage(false)], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(0), style, new() { SelectVisibleTiles = true }, [new(0, 0, 0)]);
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device);
        var rasterizer = new TileRasterizer(device);
        Assert.Throws<ArgumentOutOfRangeException>(() => map.CreateTileViewport(text, rasterizer, new() { MaxConcurrentBuilds = 0 }));
        await using MapTileViewport viewport = map.CreateTileViewport(text, rasterizer, new() { PreviewGeometry = _ => true });
        map.SetViewport(new(128, 128));
        await PumpTilesAsync(map, viewport, frame =>
        {
            Assert.False(frame.IsPreview);
            return frame.IsComplete;
        });
    }

    /// <summary>Visible geometry remains available while two labeled tiles prepare concurrently.</summary>
    /// <returns>The initial and final presentation checks.</returns>
    [Fact]
    public async Task TileViewportPreviewsGeometryBeforeConcurrentLabelsAsync()
    {
        using var bothStarted = new CountdownEvent(2);
        int calls = 0;
        var path = new PathBuilder2D();
        path.MoveTo(Vector2.Zero);
        path.LineTo(new(8, 0));
        path.LineTo(new(8, 8));
        path.Close();
        var outline = new TextGeometry2D(path.Build(), PaintGraph2D.Solid(new(1, 1, 1, 1)));
        var source = new MapTileLabelSource((_, name) =>
        {
            if (Interlocked.Increment(ref calls) <= 2)
            {
                bothStarted.Signal();
                Assert.True(bothStarted.Wait(TimeSpan.FromSeconds(5)));
            }

            return TextLayout2D.FromDrawings(name, new(0, 0, 8, 8), new(0, 0, 8, 8), 1, [outline]);
        });
        var style = new MapStyle("recording", "preview", new(0, 0, 0, 1), [new("water", new(0, 0, 1, 1)), MapStyleLayer.Labels("poi", MapLabelStyle.ForTile(source))]);
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("tile-preview", new Source(), [new Stage(false)], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(1), style, new() { SelectVisibleTiles = true }, [new(1, 0, 0), new(1, 1, 0)]);
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device);
        await using MapTileViewport viewport = map.CreateTileViewport(text, new TileRasterizer(device), new()
        {
            PreviewGeometry = layer => layer.SourceLayer == "water",
            MaxConcurrentBuilds = 2,
        });
        map.SetViewport(new(128, 128));
        map.SetCamera(new(0, 66.51326044311186, 1));
        MapTileFrame preview = await PumpTilesAsync(map, viewport, frame => frame.IsPreview && frame.ReadyCount > 0);
        Assert.False(preview.IsComplete);
        Assert.Equal(0, preview.Labels);
        Assert.Equal(0, Volatile.Read(ref calls));
        int previews = preview.Images.Length;
        MapTileFrame loading = await PumpTilesAsync(map, viewport, frame => !frame.IsPreview && !frame.IsComplete);
        Assert.True(loading.Images.Length >= previews);
        MapTileFrame ready = await PumpTilesAsync(map, viewport);
        Assert.False(ready.IsPreview);
        Assert.Equal(2, ready.Images.Length);
        Assert.Equal(4, ready.Labels);
    }

    /// <summary>Each tile waits for presentation before the first region of each bounded group.</summary>
    /// <param name="limit">Maximum submissions released by one presentation.</param>
    /// <returns>The admission sequence for three serialized regions.</returns>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task TileViewportPacesRegionGroupsAsync(int limit)
    {
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("tile-pacing", new Source(), [new Stage(false)], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(0), Style(false), new() { SelectVisibleTiles = true }, [new(0, 0, 0)]);
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device);
        var rasterizer = new PacedRasterizer(device);
        MapTileViewportOptions options = limit == 1 ? new() : new() { MaxRegionsPerFrame = limit };
        await using MapTileViewport viewport = map.CreateTileViewport(text, rasterizer, options);
        map.SetViewport(new(128, 128));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!rasterizer.Admissions[0].Task.IsCompleted)
        {
            map.Advance();
            viewport.Advance(Vector2.Zero, 1, TextureFormat.Rgba8Srgb);
            await Task.Delay(1, deadline.Token);
        }

        for (int i = 0; i < rasterizer.Admissions.Length; i++)
        {
            bool admitted = await rasterizer.Admissions[i].Task.WaitAsync(deadline.Token);
            Assert.Equal(i % limit != 0, admitted);
            if (!admitted)
            {
                viewport.OnFrameSubmitted();
            }
        }

        Assert.Equal(1, (await PumpTilesAsync(map, viewport)).ReadyCount);
    }

    /// <summary>Unmounting lets a new worker attach while the old GPU read is still live.</summary>
    /// <returns>Checks independent pixel scales, ownership transfer and late disconnection.</returns>
    [Fact]
    public async Task TileViewportReconnectsBeforeOldFramesRetireAsync()
    {
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("tile-remount", new Source(), [new Stage(false)], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(1), Style(false), new() { SelectVisibleTiles = true }, [new(1, 0, 0)]);
        using var device = new CpuGraphicsDevice();
        await using var firstText = new TextDrawingContext2D(device);
        await using var nextText = new TextDrawingContext2D(device);
        await using MapTileViewport first = map.CreateTileViewport(firstText, new TileRasterizer(device), new() { Unpaced = true });
        map.SetViewport(new(128, 64));
        map.SetCamera(new(-90, 66.51326044311186, 1));
        _ = await PumpTilesAsync(map, first);
        using MapTileFrameLease read = first.AcquireFrame(new(10, 20), new Vector2(1, 2), TextureFormat.Rgba8Srgb);
        DrawingImagePlacement2D image = Assert.Single(read.Frame.Images.ToArray());
        Assert.Equal(new Rect2D(10, 40, 128, 128), image.Clip);
        Assert.Equal(1024, image.Destination.Height);
        first.Disconnect();
        Assert.Throws<ObjectDisposedException>(() => first.AcquireFrame(default, 1, TextureFormat.Rgba8Srgb));
        await using MapTileViewport next = map.CreateTileViewport(nextText, new TileRasterizer(device), new() { Unpaced = true });
        first.Disconnect();
        MapTileFrame frame = await PumpTilesAsync(map, next);
        Assert.NotSame(image.Image, Assert.Single(frame.Images.ToArray()).Image);
        Assert.Equal((512u, 512u), image.Image.GetMipSize(0));
        read.Complete();
        await first.DisposeAsync();
        Assert.Throws<ObjectDisposedException>(() => image.Image.GetMipSize(0));
    }

    /// <summary>A borrowed frame survives pan, zoom and out-of-order completion without manual submission signals.</summary>
    /// <param name="cancelReplacement">Whether to abandon the first frame that replaced the old image.</param>
    /// <returns>The completed image ownership checks.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TileViewportLeasesProtectImagesAcrossUpdatesAsync(bool cancelReplacement)
    {
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("tile-leases", new Source(), [new Stage(false)], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(1, 2), Style(false), new() { SelectVisibleTiles = true }, [new(1, 0, 0)]);
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device);
        await using MapTileViewport viewport = map.CreateTileViewport(text, new TileRasterizer(device), new() { Unpaced = true });
        map.SetViewport(new(128, 128));
        map.SetCamera(new(-90, 66.51326044311186, 1));
        using MapTileFrameLease first = await AcquireReadyAsync();
        DrawingImagePlacement2D original = Assert.Single(first.Frame.Images.ToArray());
        MapTileFrame statistics = first.Frame.Statistics();
        Assert.True(statistics.Images.IsEmpty);
        Assert.Equal(1, statistics.ReadyCount);
        Assert.Throws<InvalidOperationException>(() => viewport.Advance(default, 1, TextureFormat.Rgba8Srgb));
        Assert.Throws<InvalidOperationException>(() => viewport.ReleaseRetired());

        map.Pan(new(16, 0));
        using (MapTileFrameLease panned = await AcquireReadyAsync())
        {
            DrawingImagePlacement2D moved = Assert.Single(panned.Frame.Images.ToArray());
            Assert.Same(original.Image, moved.Image);
            Assert.Equal(original.Destination.X + 16, moved.Destination.X);
            Assert.Equal(original, Assert.Single(first.Frame.Images.ToArray()));
            panned.Complete();
        }

        map.SetCamera(map.Camera with { Zoom = 1.5 });
        using MapTileFrameLease replacement = await AcquireReadyAsync();
        Assert.NotSame(original.Image, Assert.Single(replacement.Frame.Images.ToArray()).Image);
        if (cancelReplacement)
        {
            replacement.Dispose();
        }
        else
        {
            replacement.Complete();
        }

        Assert.Throws<ObjectDisposedException>(() => replacement.Frame);
        Assert.Equal((512u, 512u), original.Image.GetMipSize(0));
        first.Complete();
        if (cancelReplacement)
        {
            Assert.Equal((512u, 512u), original.Image.GetMipSize(0));
            using MapTileFrameLease next = await AcquireReadyAsync();
            next.Complete();
        }

        Assert.Throws<ObjectDisposedException>(() => original.Image.GetMipSize(0));
        viewport.ReleaseRetired();

        async Task<MapTileFrameLease> AcquireReadyAsync()
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (true)
            {
                map.Advance();
                MapTileFrameLease lease = viewport.AcquireFrame(default, 1, TextureFormat.Rgba8Srgb);
                if (lease.Frame.IsComplete)
                {
                    return lease;
                }

                Exception? error = lease.Frame.Error;
                lease.Dispose();
                Assert.Null(error);
                await Task.Delay(1, deadline.Token);
            }
        }
    }

    /// <summary>A denied reservation is retryable, but exceeding the tile's hard limit is a producer failure.</summary>
    /// <param name="hardLimit">Whether the limit applies to a single tile instead of the shared cache.</param>
    /// <returns>The completed budget checks.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TileViewportDistinguishesBudgetPressureFromFailureAsync(bool hardLimit)
    {
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("tile-pressure", new Source(), [new Stage(false)], memory, new Runtime());
        var id = new MapTileId(1, 0, 0);
        await using var map = new MapSession(manager, new Tiles(1), Style(false), new() { SelectVisibleTiles = true }, [id]);
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device);
        MapTileViewportOptions options = hardLimit ? new() { MaxTileCommandBytes = 5000 } : new() { MaxCommandBytes = 5000 };
        await using MapTileViewport viewport = map.CreateTileViewport(text, new TileRasterizer(device), options);
        map.SetViewport(new(128, 128));
        map.SetCamera(new(-90, 66.51326044311186, 1));
        MapTileFrame blocked = await PumpTilesAsync(map, viewport, frame => frame.Error is not null || frame.BudgetLimitedCount != 0);
        Assert.False(blocked.IsComplete);
        Assert.Equal(hardLimit ? 0 : 1, blocked.BudgetLimitedCount);
        Assert.Equal(hardLimit ? MapTileState.Failed : MapTileState.BudgetLimited, viewport.GetState(id, out Exception? error));
        Assert.Equal(hardLimit, error is not null);
        Assert.Same(error, blocked.Error);
        Assert.Equal(0, blocked.ReservedBytes);
        Assert.Equal(0, blocked.CommandBytes);
        for (int i = 0; i < 5; i++)
        {
            Assert.Equal(1, PumpTiles(map, viewport).CommandBuilds);
        }
    }

    /// <summary>Three small tiles can prepare both neighbors under a modest command budget.</summary>
    /// <param name="budget">A small cache or one of the previously blocked prefetch budgets.</param>
    /// <returns>The finished visible and preloaded images.</returns>
    [Theory]
    [InlineData(64L * 1024)]
    [InlineData(384L * 1024 * 1024)]
    [InlineData(512L * 1024 * 1024)]
    public async Task TileViewportUsesTileCostForPrefetchAsync(long budget)
    {
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("tile-prefetch", new Source(), [new Stage(false)], memory, new Runtime());
        MapTileId[] ids = [new(2, 0, 1), new(2, 1, 1), new(2, 2, 1)];
        await using var map = new MapSession(manager, new Tiles(2), Style(false), new() { SelectVisibleTiles = true, VirtualizeDrawingContent = true }, ids);
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device);
        await using MapTileViewport viewport = map.CreateTileViewport(text, new TileRasterizer(device), new() { MaxCommandBytes = budget });
        map.SetViewport(new(128, 128));
        map.SetCamera(new(-45, 40.979898, 2));
        MapTileFrame ready = await PumpTilesAsync(map, viewport, frame =>
        {
            Assert.InRange(frame.CommandBytes + frame.ReservedBytes, 0, budget);
            return frame.IsComplete && frame.RetainedCount == 3;
        });

        Assert.Equal(1, ready.VisibleCount);
        Assert.Equal(3, ready.CommandBuilds);
        Assert.Equal(3, map.PublishedTiles);
        Assert.All(ids, id => Assert.Equal(MapTileState.Ready, viewport.GetState(id, out _)));
    }

    /// <summary>Per-tile label admission uses the explicit tile limit even when session recording differs.</summary>
    /// <param name="sessionLimit">The direct recording limit.</param>
    /// <param name="tileLimit">The number of labels to accept from the two available points.</param>
    /// <returns>The finished label check.</returns>
    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    public async Task TileViewportHasSeparateLabelLimitAsync(int sessionLimit, int tileLimit)
    {
        var path = new PathBuilder2D();
        path.MoveTo(Vector2.Zero);
        path.LineTo(new(8, 0));
        path.LineTo(new(8, 8));
        path.Close();
        var outline = new TextGeometry2D(path.Build(), PaintGraph2D.Solid(new(1, 1, 1, 1)));
        var source = new MapTileLabelSource((_, name) => TextLayout2D.FromDrawings(name, new(0, 0, 8, 8), new(0, 0, 8, 8), 1, [outline]));
        var style = new MapStyle("recording", "tile-limits", new(0, 0, 0, 1), [MapStyleLayer.Labels("poi", MapLabelStyle.ForTile(source))]);
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("tile-limits", new Source(), [new Stage(false)], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(0), style, new() { SelectVisibleTiles = true, MaxLabels = sessionLimit }, [new(0, 0, 0)]);
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device);
        await using MapTileViewport viewport = map.CreateTileViewport(text, new TileRasterizer(device), new() { MaxLabelsPerTile = tileLimit });
        map.SetViewport(new(128, 128));
        MapTileFrame ready = await PumpTilesAsync(map, viewport);
        Assert.Equal(tileLimit, ready.Labels);
    }

    /// <summary>Each image becomes visible independently and revisiting a tile only changes its placement.</summary>
    /// <returns>The progressive publication, clipping and reuse checks.</returns>
    [Fact]
    public async Task TileViewportPublishesIndividuallyAndReusesImagesOnPanAsync()
    {
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("tile-pan", new Source(), [new Stage(false)], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(1), Style(false), new() { SelectVisibleTiles = true, MaxRetainedDrawingCpuBytes = 0 }, [new(1, 0, 0), new(1, 1, 0)]);
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device);
        await using MapTileViewport viewport = map.CreateTileViewport(text, new TileRasterizer(device));
        map.SetViewport(new(128, 128));
        map.SetCamera(new(0, 66.51326044311186, 1));
        MapTileFrame partialFrame = await PumpTilesAsync(map, viewport, frame => frame.ReadyCount == 1);
        Assert.False(partialFrame.IsComplete);
        Assert.Equal(2, partialFrame.VisibleCount);
        Assert.Single(partialFrame.Images.ToArray());

        MapTileFrame ready = await PumpTilesAsync(map, viewport);
        Assert.Equal(2, ready.ReadyCount);
        Assert.Equal(2, ready.CommandBuilds);
        Assert.Equal(2, ready.VisibleRenders);
        DrawingImagePlacement2D[] initial = ready.Images.ToArray();
        Assert.All(initial, placement => Assert.Equal(new Rect2D(10, 20, 128, 128), placement.Clip));
        map.Pan(new(256, 0));
        MapTileFrame west = PumpTiles(map, viewport);
        Assert.True(west.IsComplete);
        DrawingImagePlacement2D single = Assert.Single(west.Images.ToArray());
        DrawingImagePlacement2D original = Assert.Single(initial, placement => placement.Image == single.Image);
        Assert.Equal(original.Destination.X + 256, single.Destination.X);
        map.Pan(new(-256, 0));
        MapTileFrame returned = PumpTiles(map, viewport);
        Assert.True(returned.IsComplete);
        Assert.Equal(initial, returned.Images.ToArray());
        Assert.Equal(ready.CommandBuilds, returned.CommandBuilds);
        Assert.Equal(ready.Renders, returned.Renders);
    }

    /// <summary>Zoom uses a scaled image until replacement and style changes invalidate previous content.</summary>
    /// <returns>The generation and presentation lifetime checks.</returns>
    [Fact]
    public async Task TileViewportKeepsZoomFallbackUntilReplacementAsync()
    {
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("tile-zoom", new Source(), [new Stage(false)], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(1, 2), Style(false), new() { SelectVisibleTiles = true, MaxRetainedDrawingCpuBytes = 0 }, [new(1, 0, 0)]);
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device);
        await using MapTileViewport viewport = map.CreateTileViewport(text, new TileRasterizer(device));
        map.SetViewport(new(128, 128));
        map.SetCamera(new(-90, 66.51326044311186, 1));
        MapTileFrame ready = await PumpTilesAsync(map, viewport);
        IGraphicsTexture image = Assert.Single(ready.Images.ToArray()).Image;
        map.SetCamera(map.Camera with { Zoom = 1.5 });
        MapTileFrame pending = PumpTiles(map, viewport);
        Assert.False(pending.IsComplete);
        Assert.Equal(0, pending.ReadyCount);
        DrawingImagePlacement2D fallback = Assert.Single(pending.Images.ToArray());
        Assert.Same(image, fallback.Image);
        Assert.InRange(fallback.Destination.Width, 724, 725);

        MapTileFrame replaced = await PumpTilesAsync(map, viewport);
        IGraphicsTexture replacement = Assert.Single(replaced.Images.ToArray()).Image;
        Assert.NotSame(image, replacement);
        Assert.Equal((512u, 512u), image.GetMipSize(0));
        viewport.ReleaseRetired();
        Assert.Throws<ObjectDisposedException>(() => image.GetMipSize(0));

        map.SetStyle(Style(true));
        MapTileFrame restyled = await PumpTilesAsync(map, viewport);
        Assert.NotSame(replacement, Assert.Single(restyled.Images.ToArray()).Image);
    }

    /// <summary>Retry publishes one image per source tile even when several worlds are visible.</summary>
    /// <returns>The failure, retry and world repetition checks.</returns>
    [Fact]
    public async Task TileViewportRetriesOnceForRepeatedWorldsAsync()
    {
        await using var memory = new MemoryManager();
        var stage = new Stage(false);
        await using var manager = new ResourceManager("tile-wrap", new Source(), [stage], memory, new Runtime());
        var id = new MapTileId(0, 0, 0);
        await using var map = new MapSession(manager, new Tiles(0), Style(false), new() { SelectVisibleTiles = true, MaxRetainedDrawingCpuBytes = 0 }, [id]);
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device);
        int attempts = 0;
        var rasterizer = new TileRasterizer(device, _ => ++attempts == 1 ? Task.FromException(new InvalidDataException("render failed")) : Task.CompletedTask);
        await using MapTileViewport viewport = map.CreateTileViewport(text, rasterizer);
        map.SetViewport(new(1152, 128));
        MapTileFrame failed = await PumpTilesAsync(map, viewport, frame => frame.Error is not null);
        Assert.IsType<InvalidDataException>(failed.Error);
        Assert.False(failed.IsComplete);
        Assert.Equal(MapTileState.Failed, viewport.GetState(id, out Exception? error));
        Assert.Same(failed.Error, error);
        Assert.True(failed.Images.IsEmpty);
        Assert.Equal(1, PumpTiles(map, viewport).Renders);

        viewport.Retry(id);
        MapTileFrame ready = await PumpTilesAsync(map, viewport);
        Assert.Equal(1, stage.Builds);
        Assert.Equal(MapTileState.Ready, viewport.GetState(id with { X = -1 }, out Exception? recovered));
        Assert.Null(recovered);
        Assert.Equal(1, ready.VisibleCount);
        Assert.Equal(1, ready.ReadyCount);
        Assert.Equal(2, ready.Renders);
        DrawingImagePlacement2D[] placements = ready.Images.ToArray();
        Assert.Equal([-182f, 330f, 842f], placements.Select(placement => placement.Destination.X).Order());
        Assert.All(placements, placement => Assert.Same(placements[0].Image, placement.Image));
    }

    /// <summary>Stopping the map cancels its renderer and waits for submitted work to drain.</summary>
    /// <returns>The stop and ownership checks.</returns>
    [Fact]
    public async Task TileViewportDrainsWithSessionStopAsync()
    {
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("tile-stop", new Source(), [new Stage(false)], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(0), Style(false), new() { SelectVisibleTiles = true, MaxRetainedDrawingCpuBytes = 0 }, [new(0, 0, 0)]);
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var rendering = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var drain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var rasterizer = new TileRasterizer(device, async token =>
        {
            using CancellationTokenRegistration registration = token.Register(() => cancelled.TrySetResult());
            rendering.TrySetResult();
            await drain.Task.WaitAsync(deadline.Token);
        });
        await using MapTileViewport viewport = map.CreateTileViewport(text, rasterizer);
        map.SetViewport(new(128, 128));
        try
        {
            await PumpTilesAsync(map, viewport, _ => rendering.Task.IsCompleted);
            Assert.Equal(MapTileState.Rendering, viewport.GetState(new(0, 0, 0), out _));
            map.BeginStop();
            await cancelled.Task.WaitAsync(deadline.Token);
            Assert.False(map.IsStopped);
        }
        finally
        {
            drain.TrySetResult();
        }

        while (!map.IsStopped)
        {
            map.Advance();
            await Task.Delay(1, deadline.Token);
        }
    }

    /// <summary>Changing the normalized longitude keeps the same tile image addresses across the seam.</summary>
    /// <returns>The wrapped image identity checks.</returns>
    [Fact]
    public async Task TileViewportKeepsImagesWhenCrossingDateLineAsync()
    {
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("tile-seam", new Source(), [new Stage(false)], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(4), Style(false), new() { SelectVisibleTiles = true }, [new(4, 15, 7), new(4, 0, 7)]);
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device);
        await using MapTileViewport viewport = map.CreateTileViewport(text, new TileRasterizer(device));
        map.SetViewport(new(128, 128));
        map.SetCamera(new(179, 11, 4));
        MapTileFrame start = await PumpTilesAsync(map, viewport);
        Assert.Equal(2, start.ReadyCount);
        DrawingImagePlacement2D[] previous = start.Images.ToArray();
        map.SetCamera(new(-179, 11, 4));
        MapTileFrame end = PumpTiles(map, viewport);
        Assert.True(end.IsComplete);
        Assert.Equal(start.Renders, end.Renders);
        Assert.Equal(previous.Select(item => item.Image), end.Images.ToArray().Select(item => item.Image));
    }

    /// <summary>An explicit retry restarts acquisition and then runs the normal drawing stages.</summary>
    /// <returns>The recovered tile checks.</returns>
    [Fact]
    public async Task TileViewportRestartsFailedSourceAsync()
    {
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("tile-retry", new Source(), [new TransientTileStage()], memory, new Runtime());
        var id = new MapTileId(0, 0, 0);
        await using var map = new MapSession(manager, new Tiles(0), Style(false), new(), [id]);
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device);
        await using MapTileViewport viewport = map.CreateTileViewport(text, new TileRasterizer(device));
        map.SetViewport(new(128, 128));
        MapTileFrame failed = await PumpTilesAsync(map, viewport, frame => frame.Error is not null);
        Assert.Equal(MapTileState.Failed, viewport.GetState(id, out Exception? error));
        Assert.Same(failed.Error, error);
        Assert.Equal(0, failed.CommandBuilds);
        viewport.Retry(id);
        Assert.Equal(MapTileState.Loading, viewport.GetState(id, out _));
        MapTileFrame ready = await PumpTilesAsync(map, viewport);
        Assert.Equal(1, ready.ReadyCount);
        Assert.Equal(MapTileState.Ready, viewport.GetState(id, out _));
    }

    private static MapTileFrame PumpTiles(MapSession map, MapTileViewport viewport)
    {
        viewport.ReleaseRetired();
        map.Advance();
        MapTileFrame frame = viewport.Advance(new Vector2(10, 20), 1, TextureFormat.Rgba8Srgb);
        viewport.OnFrameSubmitted();
        return frame;
    }

    private static async Task<MapTileFrame> PumpTilesAsync(MapSession map, MapTileViewport viewport, Func<MapTileFrame, bool>? until = null)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (true)
        {
            MapTileFrame frame = PumpTiles(map, viewport);
            if (until?.Invoke(frame) == true)
            {
                return frame;
            }

            Assert.Null(frame.Error);
            if (until is null && frame.IsComplete)
            {
                return frame;
            }

            await Task.Delay(1, deadline.Token);
        }
    }

    private sealed class TransientTileStage : IResourceSourceStage<MapTileContent>
    {
        private readonly Stage _inner = new(false);
        private bool _failed;

        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            if (_failed)
            {
                return _inner.BuildAsync(context, cancellationToken);
            }

            _failed = true;
            return ValueTask.FromException<MapTileContent>(new InvalidDataException("Temporary source failure."));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => _inner.ReleaseAsync(resource);
    }

    private sealed class PacedRasterizer(CpuGraphicsDevice device) : IDrawingTileRasterizer2D
    {
        internal TaskCompletionSource<bool>[] Admissions { get; } = [new(), new(), new()];

        public async Task<(IGraphicsTexture Image, int Regions)> RenderAsync(DrawingScene2D scene, uint width, uint height, TextureFormat format, Func<CancellationToken, Task> nextFrame, CancellationToken cancellationToken = default)
        {
            foreach (TaskCompletionSource<bool> admission in Admissions)
            {
                Task wait = nextFrame(cancellationToken);
                admission.SetResult(wait.IsCompletedSuccessfully);
                await wait;
            }

            return (device.CreateTexture(new() { Width = width, Height = height, Format = format, Usage = TextureUsage.Sampled }), Admissions.Length);
        }
    }

    private sealed class TileRasterizer(CpuGraphicsDevice device, Func<CancellationToken, Task>? render = null) : IDrawingTileRasterizer2D
    {
        public async Task<(IGraphicsTexture Image, int Regions)> RenderAsync(DrawingScene2D scene, uint width, uint height, TextureFormat format, Func<CancellationToken, Task> nextFrame, CancellationToken cancellationToken = default)
        {
            await nextFrame(cancellationToken);
            if (render is not null)
            {
                await render(cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            return (device.CreateTexture(new() { Width = width, Height = height, Format = format, Usage = TextureUsage.Sampled }), 1);
        }
    }
}
