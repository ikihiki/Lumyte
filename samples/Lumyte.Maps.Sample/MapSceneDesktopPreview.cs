using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Text;
using Lumyte.Maps.UI;
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Automation;

namespace Lumyte.Maps.Sample;

/// <summary>Composes fixed UI and a scene-owned map viewport through one standard graphics session.</summary>
internal sealed class MapSceneDesktopPreview : IUiDrawingPreview
{
    private static MapSceneDesktopPreview? _current;
    private readonly Func<(MapSession Map, IUiAutomationHost Host)?> _source;
    private readonly GraphicsPipelineSession _session;
    private readonly TextDrawingContext2D _text;
    private readonly DrawingPipelineResources2D _resources;
    private readonly DrawingRenderer2D _renderer;
    private readonly DrawingScene2D _scene = new();
    private readonly DrawingScenePlacementCache2D _chrome = new();
    private readonly DrawingNodeId2D _chromeNode;
    private readonly Definition _definition;
    private readonly string? _diagnostics = Environment.GetEnvironmentVariable("LUMYTE_MAP_DESKTOP_DIAGNOSTICS");
    private readonly string? _variant = Environment.GetEnvironmentVariable("LUMYTE_MAP_DESKTOP_VARIANT");
    private MapDrawingScene2D? _map;
    private long _frames;
    private GlyphFrame? _glyphFrame;

    internal MapSceneDesktopPreview(IGraphicDevice device, Func<(MapSession Map, IUiAutomationHost Host)?> source)
    {
        _source = source;
        _text = new(device);
        _session = new(device, new GraphicsSessionLayoutBuilder().Build(), new() { MaxResidentBytes = 2L * 1024 * 1024 * 1024 });
        _resources = new(device);
        _renderer = MapTextRendering.Builder().Build(_session);
        _definition = new(_renderer, _resources);
        _chromeNode = _scene.Insert(_scene.Root, 0, new DrawList2D([]));
        Volatile.Write(ref _current, this);
    }

    public void Dispose()
    {
        Interlocked.CompareExchange(ref _current, null, this);
        _map?.Dispose();
        _scene.Dispose();
        _renderer.Dispose();
        _session.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _resources.Dispose();
        _text.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    public async Task DrawAsync(DrawingSnapshot2D snapshot, RenderTarget2D target, TextureBarrierDesc attachmentBarrier)
    {
        long started = Stopwatch.GetTimestamp();
        await _text.AdvanceAsync();
        DrawList2D chrome = _chrome.Get(((IDrawingSceneSource2D)snapshot).Entries);
        if (_chrome.Changed && _variant != "MapOnly")
        {
            _scene.ReplaceContent(_chromeNode, chrome);
        }

        double chromeMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        double syncActionMilliseconds = 0;
        var glyphFrame = new GlyphFrame(_frames + 1, default) { IsMapPresentationReady = _variant == "ChromeOnly" };
        MapCamera? camera = null;
        long snapshotTimestamp = 0;
        Vector2 mapOffset = default;
        Vector2 rootSize = default;
        Vector2 mapSize = default;
        long syncStarted = Stopwatch.GetTimestamp();
        if (_source() is { } source && _variant != "ChromeOnly")
        {
            await source.Host.RunOnUiThreadAsync(
                surface =>
            {
                long actionStarted = Stopwatch.GetTimestamp();
                _map ??= new(source.Map, _scene, _scene.Root, 1, 512L * 1024 * 1024);
                float scale = target.View.Texture.Width / surface.RootElement.Size.X;
                _map.TextContext = _text;
                _map.TextPhysicalScale = scale;
                _map.Update();
                glyphFrame = glyphFrame with
                {
                    ContentBuilds = _map.ContentBuilds,
                    LabelContentBuilds = _map.LabelContentBuilds,
                    RetainedTiles = _map.RetainedTiles,
                    RetainedCpuBytes = _map.RetainedCpuBytes,
                    PendingMapPreparations = _map.PendingMapPreparations,
                    IsMapPresentationReady = _map.IsMapPresentationReady,
                    PendingTextLabels = _map.PendingTextLabels,
                    MapPreparationBuilds = _map.MapPreparationBuilds,
                    MapPreparationMilliseconds = _map.MapPreparationMilliseconds,
                    MapPreparationError = _map.MapPreparationError?.Message,
                    MapPreparationRetainedBytes = _map.MapPreparationRetainedBytes,
                    MapPreparationReservedBytes = _map.MapPreparationReservedBytes,
                };
                camera = source.Map.Camera;
                snapshotTimestamp = Stopwatch.GetTimestamp();
                MapElement element = FindMap(surface.RootElement) ?? throw new InvalidOperationException("The map element is not mounted.");
                Vector2 offset = Vector2.Zero;
                for (UiElement? current = element; current is not null; current = current.Parent)
                {
                    offset += new Vector2(current.Bounds.X, current.Bounds.Y);
                }

                _scene.SetTransform(_map.Node, Matrix3x2.CreateTranslation(offset) * Matrix3x2.CreateScale(scale));
                mapOffset = offset;
                rootSize = surface.RootElement.Size;
                mapSize = element.Size;
                syncActionMilliseconds = Stopwatch.GetElapsedTime(actionStarted).TotalMilliseconds;
                return true;
            });
        }

        double syncMilliseconds = Stopwatch.GetElapsedTime(syncStarted).TotalMilliseconds;
        long sessionStarted = Stopwatch.GetTimestamp();
        using DrawingSceneReadLease2D read = _scene.Borrow();
        TextureDesc description = new() { Width = target.View.Texture.Width, Height = target.View.Texture.Height, Format = target.View.Texture.Format, Usage = target.View.Texture.Usage };
        var output = new DrawingTarget2D { Description = description, Image = new(target.View.Texture, attachmentBarrier.BeforeState, attachmentBarrier.Before), PixelScale = 1, LoadOp = AttachmentLoadOp.Clear, ClearColor = target.ClearColor };
        try
        {
            await _session.ExecuteAsync(_definition, (read, output));
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"scene-map: render failed: {error}");
            throw;
        }

        glyphFrame = glyphFrame with { Statistics = _text.Statistics };
        Volatile.Write(ref _glyphFrame, glyphFrame);
        if (_diagnostics is not null)
        {
            File.AppendAllText(_diagnostics, JsonSerializer.Serialize(new { frame = _frames + 1, camera, snapshotTimestamp, chromeChanged = _chrome.Changed, chromeMilliseconds, syncMilliseconds, syncActionMilliseconds, appendMilliseconds = _definition.ElapsedMilliseconds, sessionMilliseconds = Stopwatch.GetElapsedTime(sessionStarted).TotalMilliseconds, totalMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds, mapOffsetX = mapOffset.X, mapOffsetY = mapOffset.Y, rootWidth = rootSize.X, rootHeight = rootSize.Y, mapWidth = mapSize.X, mapHeight = mapSize.Y, targetWidth = target.View.Texture.Width, targetHeight = target.View.Texture.Height, entries = ((IDrawingSceneSource2D)read).Entries.Count, builds = glyphFrame.ContentBuilds, labelBuilds = glyphFrame.LabelContentBuilds, glyphFrame.PendingMapPreparations, glyphFrame.IsMapPresentationReady, glyphFrame.PendingTextLabels, glyphFrame.MapPreparationBuilds, glyphFrame.MapPreparationMilliseconds, glyphFrame.MapPreparationError, glyphFrame.MapPreparationRetainedBytes, glyphFrame.MapPreparationReservedBytes, glyphs = glyphFrame.Statistics, completedTimestamp = Stopwatch.GetTimestamp() }) + Environment.NewLine);
        }

        if (++_frames % 120 == 0)
        {
            Console.WriteLine($"scene-map: frame={_frames}, cpu+gpu={Stopwatch.GetElapsedTime(started).TotalMilliseconds:F2}ms, registered={glyphFrame.RetainedTiles}, builds={glyphFrame.ContentBuilds}, cpu={glyphFrame.RetainedCpuBytes}, mapPending={glyphFrame.PendingMapPreparations}, mapBuilds={glyphFrame.MapPreparationBuilds}");
        }
    }

    internal static async Task WaitForGlyphsSettledAsync(CancellationToken token)
    {
        long frame = -1, generations = -1, mapPreparations = -1;
        int quiet = 0;
        while (quiet < 12)
        {
            MapSceneDesktopPreview? current = Volatile.Read(ref _current);
            GlyphFrame? snapshot = current is null ? null : Volatile.Read(ref current._glyphFrame);
            if (snapshot is not null && snapshot.Frame != frame)
            {
                frame = snapshot.Frame;
                quiet = snapshot.Statistics.PendingBlocks == 0 && snapshot.PendingMapPreparations == 0 && snapshot.IsMapPresentationReady && snapshot.PendingTextLabels == 0 && snapshot.Statistics.Generations == generations && snapshot.MapPreparationBuilds == mapPreparations ? quiet + 1 : 0;
                generations = snapshot.Statistics.Generations;
                mapPreparations = snapshot.MapPreparationBuilds;
            }

            await Task.Delay(20, token);
        }

        Console.WriteLine($"scene-map: glyph cache and map preparation settled; generations={generations}, mapBuilds={mapPreparations}");
    }

    private static MapElement? FindMap(UiElement root)
    {
        if (root is MapElement map)
        {
            return map;
        }

        foreach (UiElement child in root.Children)
        {
            if (FindMap(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private sealed record GlyphFrame(long Frame, TextDrawingStatistics2D Statistics)
    {
        internal long ContentBuilds { get; init; }

        internal long LabelContentBuilds { get; init; }

        internal int RetainedTiles { get; init; }

        internal long RetainedCpuBytes { get; init; }

        internal int PendingMapPreparations { get; init; }

        internal bool IsMapPresentationReady { get; init; }

        internal int PendingTextLabels { get; init; }

        internal long MapPreparationBuilds { get; init; }

        internal double MapPreparationMilliseconds { get; init; }

        internal string? MapPreparationError { get; init; }

        internal long MapPreparationRetainedBytes { get; init; }

        internal long MapPreparationReservedBytes { get; init; }
    }

    private sealed class Definition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        internal double ElapsedMilliseconds { get; private set; }

        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
        {
            long started = Stopwatch.GetTimestamp();
            renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
            ElapsedMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }
    }
}
