using System.Diagnostics;
using System.Text.Json;
using Lumyte.Graphics.Text;
using Lumyte.Maps.UI;

namespace Lumyte.Maps.Sample;

/// <summary>Collects presentation statistics without participating in rendering.</summary>
internal sealed class MapSceneDiagnostics
{
    private readonly string? _diagnostics = Environment.GetEnvironmentVariable("LUMYTE_MAP_DESKTOP_DIAGNOSTICS");
    private Exception? _lastError;
    private long _frames;
    private MapTileFrame? _lastFrame;

    internal string? Variant { get; } = Environment.GetEnvironmentVariable("LUMYTE_MAP_DESKTOP_VARIANT");

    internal long? LastVisibleRenders => Volatile.Read(ref _lastFrame)?.VisibleRenders;

    internal void Record(MapTilePresentation presentation)
    {
        MapTileFrame tiles = presentation.Tiles;
        if (tiles.Error is not null && tiles.Error != _lastError)
        {
            Console.Error.WriteLine($"scene-map: tile preparation failed: {tiles.Error}");
        }

        _lastError = tiles.Error;
        Volatile.Write(ref _lastFrame, tiles);
        long number = Interlocked.Increment(ref _frames);
        double total = Stopwatch.GetElapsedTime(presentation.Timing.Started, presentation.Timing.Completed).TotalMilliseconds;
        if (_diagnostics is not null)
        {
            string line = JsonSerializer.Serialize(new
            {
                frame = number,
                camera = presentation.Camera,
                snapshotTimestamp = presentation.Captured,
                chromeChanged = presentation.Timing.Updated,
                chromeMilliseconds = presentation.Timing.RecordingMilliseconds,
                viewportMilliseconds = presentation.CaptureMilliseconds,
                viewportAllocatedBytes = presentation.AllocatedBytes,
                appendMilliseconds = presentation.Timing.AppendMilliseconds,
                submittedTimestamp = presentation.Timing.Submitted,
                totalMilliseconds = total,
                mapOffsetX = presentation.Transform.M31 / presentation.Transform.M11,
                mapOffsetY = presentation.Transform.M32 / presentation.Transform.M22,
                rootWidth = presentation.Timing.Width / presentation.Transform.M11,
                rootHeight = presentation.Timing.Height / presentation.Transform.M22,
                mapWidth = presentation.Size.X,
                mapHeight = presentation.Size.Y,
                targetWidth = presentation.Timing.Width,
                targetHeight = presentation.Timing.Height,
                builds = tiles.CommandBuilds,
                labelBuilds = tiles.Labels,
                PendingMapPreparations = tiles.IsComplete == true ? 0 : tiles.Pending,
                IsMapPresentationReady = tiles.IsComplete,
                PendingTextLabels = 0,
                MapPreparationBuilds = tiles.Renders,
                MapPreparationMilliseconds = tiles.PreparationMilliseconds,
                preparedTile = tiles.PreparedTile,
                styleMilliseconds = tiles.StyleMilliseconds,
                atlasAccessWaitMilliseconds = tiles.AtlasAccessWaitMilliseconds,
                MapPreparationError = tiles.Error?.Message,
                MapPreparationRetainedBytes = tiles.ImageBytes,
                MapPreparationReservedBytes = tiles.ReservedBytes,
                glyphs = tiles.Text,
                displayedLabels = tiles.Labels,
                publishedViewportTiles = tiles.Regions,
                totalViewportTiles = tiles.VisibleCount + tiles.Regions - tiles.ReadyCount,
                baseViewportTiles = tiles.VisibleCount,
                viewportUploadPending = tiles.Pending > 0,
                visibleRenders = tiles.VisibleRenders,
                visibleResults = tiles.ReadyCount,
                tiles.IsPreview,
                tiles.ReusedGeometryCount,
                tiles.CompositedCount,
                retainedTiles = tiles.RetainedCount,
                commandBytes = tiles.CommandBytes,
                completedTimestamp = presentation.Timing.Completed,
            });
            File.AppendAllText(_diagnostics, line + Environment.NewLine);
        }

        if (number % 120 == 0)
        {
            Console.WriteLine($"scene-map: frame={number}, cpu+gpu={total:F2}ms, registered={tiles.RetainedCount}, builds={tiles.CommandBuilds}, cpu={tiles.CommandBytes}, mapPending={tiles.Pending}, mapBuilds={tiles.Renders}");
        }
    }

    internal string TileDiagnostics()
    {
        MapTileFrame? frame = Volatile.Read(ref _lastFrame);
        return frame is null ? "waiting for first frame" : $"labels={frame.Labels}; retainedTiles={frame.RetainedCount}; commandBytes={frame.CommandBytes}; imageBuilds={frame.Renders}; drawingError={frame.Error?.Message}";
    }

    internal async Task WaitForGlyphsSettledAsync(CancellationToken token)
    {
        if (Variant == "ChromeOnly")
        {
            return;
        }

        long frame = -1, generations = -1, mapPreparations = -1;
        int quiet = 0;
        while (quiet < 12)
        {
            if (Volatile.Read(ref _frames) != frame)
            {
                frame = Volatile.Read(ref _frames);
                MapTileFrame? snapshot = Volatile.Read(ref _lastFrame);
                TextDrawingStatistics2D text = snapshot?.Text ?? default;
                long renders = snapshot?.Renders ?? 0;
                quiet = snapshot?.IsComplete == true && text.PendingBlocks == 0 && text.Generations == generations && renders == mapPreparations ? quiet + 1 : 0;
                generations = text.Generations;
                mapPreparations = renders;
            }

            await Task.Delay(20, token);
        }

        Console.WriteLine($"scene-map: glyph cache and map preparation settled; generations={generations}, mapBuilds={mapPreparations}");
    }
}
