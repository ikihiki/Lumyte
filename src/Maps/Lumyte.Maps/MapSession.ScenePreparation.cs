using System.Diagnostics;
using System.Numerics;
using Lumyte.Execution;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Resources;

namespace Lumyte.Maps;

/// <summary>Builds immutable scene input on the resource CPU executor, then publishes on the map owner.</summary>
public sealed partial class MapSession
{
    private readonly Dictionary<MapDrawingScene2D, ScenePreparation> _scenePreparations = [];
    private readonly List<SceneBuild> _sceneBuilds = [];

    internal void ReleaseDrawingScene(MapDrawingScene2D drawing)
    {
        if (_scenePreparations.Remove(drawing, out ScenePreparation? preparation))
        {
            preparation.Build?.Cancel();
        }
    }

    private bool TryPrepareDrawingScene(MapDrawingScene2D drawing, List<DrawItem> items, out ScenePlan? plan)
    {
        plan = null;
        if (_stopping)
        {
            return false;
        }

        if (!_scenePreparations.TryGetValue(drawing, out ScenePreparation? state))
        {
            state = new();
            _scenePreparations.Add(drawing, state);
        }

        bool completedNow = false;
        if (state.Build is { Operation.IsCompleted: true } completed)
        {
            state.Build = null;
            drawing.PendingMapPreparations = 0;
            drawing.MapPreparationReservedBytes = 0;
            drawing.MapPreparationMilliseconds = completed.Milliseconds;
            if (completed.Error is { } error)
            {
                // Scheduler admission is transient; keep demand retryable without a camera change.
                drawing.MapPreparationError = error is ExecutionQueueFullException ? null : error;
                state.FailedRevision = error is ExecutionQueueFullException ? null : completed.Revision;
            }
            else if (completed.Result is { } result)
            {
                completedNow = true;
                state.Ready = result;
                drawing.MapPreparationRetainedBytes = result.Bytes;
                drawing.MapPreparationBuilds++;
            }
        }

        if (state.Build is not null)
        {
            // Only one job is outstanding. Capture the newest demand after it finishes,
            // rather than retaining a queue of obsolete camera snapshots and tile pins.
            return false;
        }

        var demands = new List<SceneDemand>();
        for (int pass = 0; pass < _style.Layers.Count; pass++)
        {
            MapStyleLayer paint = _style.Layers[pass];
            foreach (DrawItem item in items)
            {
                if (TryPlacement(item, paint, out Placement placement, out int copies))
                {
                    if (demands.Count >= _options.MaxRecordingCpuBytes / 256)
                    {
                        throw new InvalidOperationException("Map scene snapshot exceeds its CPU reservation.");
                    }

                    demands.Add(new(pass, item.Entry.Lease!.Value, item.Entry.Id, item.Owner, paint, placement, copies));
                }
            }
        }

        if (state.Ready is { } ready && ready.Matches(_style, Camera, _viewport, demands, completedNow))
        {
            drawing.PendingMapPreparations = ready.Matches(_style, Camera, _viewport, demands) ? 0 : 1;
            plan = ready;
            return true;
        }

        if (state.FailedRevision == DisplayRevision)
        {
            return false;
        }

        ReclaimScenePreparationSpace(drawing, state, demands);
        long reservation = Math.Min(_options.MaxRecordingCpuBytes, drawing.MaxCpuBytes - drawing.RetainedCpuBytes - drawing.MapPreparationRetainedBytes);
        if (reservation < 1024 + (demands.Count * 256L))
        {
            drawing.MapPreparationError = new InvalidOperationException("Map scene preparation exceeds its available CPU reservation.");
            state.FailedRevision = DisplayRevision;
            return false;
        }

        var wanted = new HashSet<SceneContentKey>(demands.Select(demand => new SceneContentKey(demand.Source, demand.Paint)));
        var sources = new HashSet<MapTileContent>(demands.Select(demand => demand.Source), ReferenceEqualityComparer.Instance);
        var pins = new List<ResourceLease<MapTileContent>>();
        try
        {
            foreach (Entry entry in items.Select(item => item.Entry).Distinct())
            {
                if (entry.Lease is not null && sources.Contains(entry.Lease.Value))
                {
                    pins.Add(entry.Reference!.Pin());
                }
            }

            var reusable = new Dictionary<SceneContentKey, SceneContent>();
            if (state.Ready is { } previous && ReferenceEquals(previous.Style, _style) && previous.Camera.Zoom == Camera.Zoom)
            {
                foreach ((SceneContentKey key, SceneContent value) in previous.Contents)
                {
                    if (wanted.Contains(key))
                    {
                        reusable.Add(key, value);
                    }
                }
            }

            // The scene owns these immutable command lists. Reuse them on revisits even
            // if the previous analysis plan contained a different visible membership.
            if (ReferenceEquals(drawing.Style, _style) && drawing.Zoom == Camera.Zoom)
            {
                foreach ((MapDrawingScene2D.TileKey key, MapDrawingScene2D.Tile tile) in drawing.Tiles)
                {
                    var contentKey = new SceneContentKey(tile.Source, _style.Layers[key.Pass]);
                    if (wanted.Contains(contentKey) && !reusable.ContainsKey(contentKey))
                    {
                        reusable.Add(contentKey, new(new(double.NaN, 0, 0, null, 0), tile.Content, tile.Bytes));
                    }
                }
            }

            var build = new SceneBuild(_style, Camera, _viewport, DisplayRevision, demands.ToArray(), reusable, pins.ToArray(), reservation, _options);
            state.Build = build;
            _sceneBuilds.Add(build);
            drawing.PendingMapPreparations = 1;
            drawing.MapPreparationReservedBytes = reservation;
            drawing.MapPreparationError = null;
            build.Operation = RunSceneBuildAsync(build);
        }
        catch
        {
            foreach (ResourceLease<MapTileContent> pin in pins)
            {
                pin.Dispose();
            }

            throw;
        }

        return false;
    }

    private void ReclaimScenePreparationSpace(MapDrawingScene2D drawing, ScenePreparation state, List<SceneDemand> demands)
    {
        if (state.Ready is { } ready && (!ReferenceEquals(ready.Style, _style) || ready.Camera.Zoom != Camera.Zoom))
        {
            state.Ready = null;
            drawing.MapPreparationRetainedBytes = 0;
        }

        long target = Math.Min(_options.MaxRecordingCpuBytes, drawing.MaxCpuBytes);
        bool EnoughSpace() => drawing.MaxCpuBytes - drawing.RetainedCpuBytes - drawing.MapPreparationRetainedBytes >= target;
        if (EnoughSpace())
        {
            return;
        }

        var activeTiles = new HashSet<MapDrawingScene2D.TileKey>();
        var activeLabels = new HashSet<MapDrawingScene2D.LabelPlanKey>();
        foreach (SceneDemand demand in demands)
        {
            for (int copy = 0; copy < demand.Copies; copy++)
            {
                double repetition = demand.Placement.First + copy;
                if (demand.Paint.Label is not null)
                {
                    activeLabels.Add(new(demand.Pass, demand.Source, demand.Owner, repetition));
                }
                else
                {
                    activeTiles.Add(new(demand.Pass, demand.Owner, repetition));
                }
            }
        }

        // Old visible content remains the pan/zoom fallback until the replacement is ready.
        bool preserveFallback = !ReferenceEquals(drawing.Style, _style) || drawing.Zoom != Camera.Zoom;
        (double cameraX, double cameraY) = Camera.Project();
        double world = 512 * Math.Pow(2, Camera.Zoom);
        bool Visible(MapDrawingScene2D.TileKey key)
        {
            double count = 1 << key.Owner.Zoom;
            double size = world / count;
            double left = (((key.Owner.X / count) + key.Copy - cameraX) * world) + (_viewport.X / 2.0);
            double top = (((key.Owner.Y / count) - cameraY) * world) + (_viewport.Y / 2.0);
            return left < _viewport.X && left + size > 0 && top < _viewport.Y && top + size > 0;
        }

        drawing.ClearPanCache();
        foreach (MapDrawingScene2D.TileKey key in drawing.Tiles.Where(pair => !activeTiles.Contains(pair.Key) && (!preserveFallback || !Visible(pair.Key))).OrderBy(pair => pair.Value.LastUse).Select(pair => pair.Key).ToArray())
        {
            if (EnoughSpace())
            {
                return;
            }

            drawing.Remove(key);
        }

        foreach (MapDrawingScene2D.LabelKey key in drawing.Labels.Where(pair => !activeLabels.Contains(new(pair.Key.Pass, pair.Key.Source, pair.Key.Owner, pair.Key.Copy)) && (!preserveFallback || !pair.Value.Visible)).OrderBy(pair => pair.Value.LastUse).Select(pair => pair.Key).ToArray())
        {
            if (EnoughSpace())
            {
                return;
            }

            drawing.RemoveLabel(key);
        }
    }

    private async Task RunSceneBuildAsync(SceneBuild build)
    {
        try
        {
            await _resources.ExecuteCpuWorkAsync<MapTileContent>(build, build.Cancellation.Token).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            build.Error = error;
        }
        finally
        {
            // Cancellation only requests a stop. Pins survive until the executor has
            // actually returned, including executors that observe cancellation late.
            foreach (ResourceLease<MapTileContent> pin in build.Pins)
            {
                pin.Dispose();
            }
        }
    }

    private void CollectSceneBuilds()
    {
        for (int index = _sceneBuilds.Count - 1; index >= 0; index--)
        {
            SceneBuild build = _sceneBuilds[index];
            if (build.Operation?.IsCompleted == true)
            {
                build.Cancellation.Dispose();
                _sceneBuilds.RemoveAt(index);
            }
        }
    }

    private async Task DisposeSceneBuildsAsync()
    {
        foreach (SceneBuild build in _sceneBuilds)
        {
            build.Cancel();
        }

        foreach (SceneBuild build in _sceneBuilds)
        {
            if (build.Operation is { } operation)
            {
                await operation.ConfigureAwait(false);
            }

            build.Cancellation.Dispose();
        }

        _sceneBuilds.Clear();
        _scenePreparations.Clear();
    }

    private readonly record struct SceneContentKey(MapTileContent Source, MapStyleLayer Paint);

    private sealed class ScenePreparation
    {
        internal SceneBuild? Build { get; set; }

        internal ScenePlan? Ready { get; set; }

        internal ulong? FailedRevision { get; set; }
    }

    private sealed record SceneContent(RecordingCost Cost, DrawList2D? Content, long Bytes);

    private sealed record SceneDemand(int Pass, MapTileContent Source, MapTileId SourceId, MapTileId Owner, MapStyleLayer Paint, Placement Placement, int Copies);

    private sealed record ScenePlan(MapStyle Style, MapCamera Camera, Vector2 Size, SceneDemand[] Demands, Dictionary<SceneContentKey, SceneContent> Contents, Dictionary<MapDrawingScene2D.TileKey, DrawList2D> Overlays, SceneLabelPlan Labels, long Bytes)
    {
        internal bool Matches(MapStyle style, MapCamera camera, Vector2 size, List<SceneDemand> demands, bool allowStaleCamera = false)
        {
            if (!ReferenceEquals(Style, style) || Camera.Zoom != camera.Zoom || Size != size || Demands.Length != demands.Count)
            {
                return false;
            }

            for (int index = 0; index < demands.Count; index++)
            {
                SceneDemand old = Demands[index], current = demands[index];
                if (old.Pass != current.Pass || !ReferenceEquals(old.Source, current.Source) || old.SourceId != current.SourceId || old.Owner != current.Owner
                    || old.Placement.First != current.Placement.First || old.Copies != current.Copies)
                {
                    return false;
                }
            }

            if (allowStaleCamera || Camera == camera)
            {
                return true;
            }

            // Screen-space paints cannot reuse their old coordinates. For labels the
            // visibility margin includes rejected candidates, preserving collision order.
            if (Overlays.Count != 0)
            {
                return false;
            }

            (double oldX, double oldY) = Camera.Project();
            (double x, double y) = camera.Project();
            double world = 512 * Math.Pow(2, camera.Zoom);
            return Math.Abs((oldX - x) * world) + 0.001 < Labels.MarginX && Math.Abs((oldY - y) * world) + 0.001 < Labels.MarginY;
        }
    }

    private sealed class SceneBuild(MapStyle style, MapCamera camera, Vector2 size, ulong revision, SceneDemand[] demands, Dictionary<SceneContentKey, SceneContent> reusable, ResourceLease<MapTileContent>[] pins, long reservation, MapSessionOptions options) : IResourceStreamWork
    {
        internal CancellationTokenSource Cancellation { get; } = new();

        internal ResourceLease<MapTileContent>[] Pins { get; } = pins;

        internal Task? Operation { get; set; }

        internal ScenePlan? Result { get; private set; }

        internal Exception? Error { get; set; }

        internal ulong Revision { get; } = revision;

        internal double Milliseconds { get; private set; }

        public ValueTask ExecuteAsync(CancellationToken cancellationToken)
        {
            long started = Stopwatch.GetTimestamp();
            try
            {
                var contents = new Dictionary<SceneContentKey, SceneContent>();
                var overlays = new Dictionary<MapDrawingScene2D.TileKey, DrawList2D>();
                var labelInputs = new List<SceneLabelInput>();
                long remaining = options.MaxRecordingCpuBytes, candidates = 0;
                long bytes = 1024 + (demands.Length * 256L);
                (double cameraX, double cameraY) = camera.Project();
                double world = 512 * Math.Pow(2, camera.Zoom);
                foreach (SceneDemand demand in demands)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var key = new SceneContentKey(demand.Source, demand.Paint);
                    if (!contents.TryGetValue(key, out SceneContent? prepared))
                    {
                        if (!reusable.TryGetValue(key, out prepared) || prepared.Cost.Zoom != camera.Zoom)
                        {
                            long metadataBudget = Math.Min(16 * 1024 * 1024, Math.Max(0, (reservation - bytes) / 4));
                            RecordingCost cost = ComputeRecordingCost(demand.Source, demand.SourceId, demand.Paint, camera.Zoom, remaining / demand.Copies, metadataBudget, options.MaxLabelCandidates, cancellationToken);
                            DrawList2D? content = prepared?.Content;
                            long contentBytes = prepared?.Bytes ?? 0;
                            if (content is null && demand.Paint.Label is null && demand.Paint.Paint.Root is SolidPaintNode2D)
                            {
                                if (cost.Bytes > reservation - bytes - cost.MetadataBytes)
                                {
                                    throw new InvalidOperationException("Map scene commands exceed their preparation reservation.");
                                }

                                content = RecordSceneTile(demand.Source, demand.Paint, camera.Zoom, world / (1 << demand.SourceId.Zoom), out contentBytes, cancellationToken);
                            }

                            prepared = new(cost, content, contentBytes);
                        }

                        bytes = checked(bytes + prepared.Bytes + prepared.Cost.MetadataBytes + 128);
                        contents.Add(key, prepared);
                    }

                    candidates = checked(candidates + (prepared.Cost.Candidates * demand.Copies));
                    remaining = checked(remaining - (prepared.Cost.Bytes * demand.Copies));
                    if (remaining < 0 || candidates > options.MaxLabelCandidates || bytes > reservation)
                    {
                        throw new InvalidOperationException("Map scene analysis exceeds its recording reservation.");
                    }

                    if (demand.Paint.Label is not null)
                    {
                        labelInputs.Add(new(demand.Pass, demand.Source, demand.SourceId, demand.Owner, demand.Paint, demand.Placement, demand.Copies, prepared.Cost.Features, camera.Zoom));
                    }
                    else if (prepared.Content is null)
                    {
                        double count = 1 << demand.SourceId.Zoom;
                        for (int copy = 0; copy < demand.Copies; copy++)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (prepared.Cost.Bytes > reservation - bytes)
                            {
                                throw new InvalidOperationException("Map scene overlay exceeds its preparation reservation.");
                            }

                            double repetition = demand.Placement.First + copy;
                            double left = (((demand.SourceId.X / count) + repetition - cameraX) * world) + (size.X / 2.0);
                            double top = (((demand.SourceId.Y / count) - cameraY) * world) + (size.Y / 2.0);
                            DrawList2D content = RecordSceneTile(demand.Source, demand.Paint, camera.Zoom, world / count, out long contentBytes, cancellationToken, left, top);
                            bytes = checked(bytes + contentBytes + 128);
                            overlays.Add(new(demand.Pass, demand.Owner, repetition), content);
                        }
                    }
                }

                SceneLabelPlan labels = BuildSceneLabelPlan(labelInputs, size, cameraX, cameraY, options.MaxLabels, reservation - bytes, cancellationToken);
                bytes = checked(bytes + labels.Bytes);
                if (bytes > reservation)
                {
                    throw new InvalidOperationException("Map scene result exceeds its CPU reservation.");
                }

                Result = new(style, camera, size, demands, contents, overlays, labels, bytes);
                return ValueTask.CompletedTask;
            }
            finally
            {
                Milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            }
        }

        internal void Cancel()
        {
            if (Operation?.IsCompleted != true)
            {
                Cancellation.Cancel();
            }
        }
    }
}
