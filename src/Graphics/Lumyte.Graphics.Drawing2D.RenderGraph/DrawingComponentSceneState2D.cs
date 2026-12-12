using System.Collections;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

// Routes ordered recordings to component-owned assets. The renderer knows no raster method.
internal sealed class DrawingComponentSceneState2D(GraphicsRendererStorage owner, DrawingComponentPolicy2D policy) : IGraphicsRendererRetainedState
{
    private readonly Dictionary<(DrawingPipelineComponent2D Component, int Occurrence), Lane> _lanes = [];
    private readonly Dictionary<(DrawingNodeId2D Node, int Run), CachedRun> _runs = [];
    private readonly HashSet<Lane> _active = [];
    private DrawingScene2D? _scene;
    private WeakReference<GraphicsPipelineBuilder>? _builder;
    private IGraphicsCommandBuffer? _recorded;
    private ulong _revision;
    private CachedRun? _firstRun;
    private int _entryCount;
    private bool _routingReady;

    internal long RoutingBuildCount { get; private set; }

    public void Dispose()
    {
        if (_scene is not null)
        {
            _scene.NodeInvalidated -= Invalidate;
            _scene = null;
        }

        ClearLanes();
        ClearRuns();
    }

    public void Recorded(IGraphicsCommandBuffer commands)
    {
        _recorded = commands;
        foreach (Lane lane in _active)
        {
            lane.State.Recorded(commands);
        }
    }

    public bool Complete(IGraphicsCommandBuffer commands)
    {
        if (!ReferenceEquals(commands, _recorded))
        {
            return false;
        }

        foreach (Lane lane in _active)
        {
            lane.State.Complete(commands);
        }

        _recorded = null;
        return true;
    }

    internal void Append(GraphicsPipelineBuilder builder, DrawingComponentScene2D source, DrawingTarget2D target, DrawingPipelineResources2D resources, DeviceCaps capabilities, CancellationToken token, Predicate<DrawingSceneEntry2D>? select = null)
    {
        if (_builder is null || !_builder.TryGetTarget(out GraphicsPipelineBuilder? previous) || !ReferenceEquals(previous, builder))
        {
            _builder = new(builder);
            _active.Clear();
        }

        if (!ReferenceEquals(_scene, source.Scene))
        {
            if (_scene is not null)
            {
                _scene.NodeInvalidated -= Invalidate;
            }

            ClearLanes();
            _active.Clear();
            ClearRuns();
            _scene = source.Scene;
            _scene.NodeInvalidated += Invalidate;
        }

        if (policy.IsUniform)
        {
            Lane lane = GetLane((policy.Fallback, 0));
            _active.Add(lane);
            lane.State.Append(builder, source, target, resources, capabilities, token, select);
            return;
        }

        if (!CanReuseRouting(source.Entries))
        {
            BuildRouting(source.Entries, token);
        }

        // Every backend consumes this guarded projection during Append and captures entry
        // values for asynchronous preparation/recording. No frame placement is cached here.
        for (CachedRun? run = _firstRun; run is not null; run = run.Next)
        {
            DrawingSceneEntry2D entry = source.Entries[run.SourceIndex];
            run.Selected = entry.Visible && (select is null || select(entry));
        }

        ClearTarget(builder, target);
        CachedRun? cursor = _firstRun;
        while (cursor is not null)
        {
            token.ThrowIfCancellationRequested();
            if (!cursor.Selected)
            {
                cursor = cursor.Next;
                continue;
            }

            Lane lane = cursor.Lane!;
            var nodes = new HashSet<DrawingNodeId2D>();
            do
            {
                if (cursor.Selected)
                {
                    nodes.Add(source.Entries[cursor.SourceIndex].Node);
                }

                cursor = cursor.Next;
            }
            while (cursor is not null && (!cursor.Selected || ReferenceEquals(cursor.Lane, lane)));

            _active.Add(lane);
            var projection = new DrawingComponentScene2D(source.Scene, new RouteEntries(source.Entries, lane.Runs));
            lane.State.Append(builder, projection, target with { LoadOp = AttachmentLoadOp.Load }, resources, capabilities, token, entry => nodes.Contains(entry.Node));
        }
    }

    private static void ClearTarget(GraphicsPipelineBuilder builder, DrawingTarget2D target)
    {
        if (target.LoadOp != AttachmentLoadOp.Clear)
        {
            return;
        }

        GraphicsPipelineTexture texture = target.Image.Linked ?? builder.GetOrImportTexture(target.Image.Texture, target.Image.InitialState, target.Image.InitialScope);
        LRgba<double> color = target.ClearColor.ToLinear<double>().PremultiplyLinear<double>();
        builder.AddPass("drawing2d.components-clear", context =>
        {
            using GraphicsPipelineRenderEncoder encoder = context.BeginRenderPass(new() { ColorAttachments = [new() { Texture = texture, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(color.R, color.G, color.B, color.A) }] });
            encoder.End();
        }).UseTexture(texture, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), discard: true);
    }

    private bool CanReuseRouting(IReadOnlyList<DrawingSceneEntry2D> entries)
    {
        if (!policy.CacheComponentSelection || !_routingReady || entries.Count != _entryCount)
        {
            return false;
        }

        for (int index = 0; index < entries.Count; index++)
        {
            DrawingSceneEntry2D entry = entries[index];
            if (!_runs.TryGetValue((entry.Node, 0), out CachedRun? run) || run.SelectionCount <= 0 || run.SourceIndex != index
                || !ReferenceEquals(run.Source, entry.Content) || run.SourceRevision != entry.ContentRevision)
            {
                return false;
            }
        }

        return true;
    }

    private void BuildRouting(IReadOnlyList<DrawingSceneEntry2D> entries, CancellationToken token)
    {
        ClearRouting();
        CachedRun? previous = null;
        var liveRuns = new HashSet<(DrawingNodeId2D Node, int Run)>();
        for (int sourceIndex = 0; sourceIndex < entries.Count; sourceIndex++)
        {
            token.ThrowIfCancellationRequested();
            DrawingSceneEntry2D entry = entries[sourceIndex];
            _runs.TryGetValue((entry.Node, 0), out CachedRun? firstRun);
            bool reuseSelection = policy.CacheComponentSelection && firstRun is { SelectionCount: > 0 }
                && ReferenceEquals(firstRun.Source, entry.Content) && firstRun.SourceRevision == entry.ContentRevision;
            IReadOnlyList<DrawingComponentPolicy2D.Run>? selected = reuseSelection ? null : policy.Select(entry.Content.Commands);
            int count = selected?.Count ?? firstRun!.SelectionCount;
            for (int index = 0; index < count; index++)
            {
                (DrawingNodeId2D Node, int Run) key = (entry.Node, index);
                _runs.TryGetValue(key, out CachedRun? cached);
                DrawingComponentPolicy2D.Run run = selected is null
                    ? new(cached!.Component, cached.First, cached.Count, cached.Occurrence)
                    : selected[index];
                if (run.Count == 0)
                {
                    continue;
                }

                Lane lane = GetLane((run.Component, run.Occurrence));
                liveRuns.Add(key);
                if (cached is null || !ReferenceEquals(cached.Source, entry.Content)
                    || cached.SourceRevision != entry.ContentRevision || !ReferenceEquals(cached.Component, run.Component)
                    || cached.First != run.First || cached.Count != run.Count || cached.Occurrence != run.Occurrence)
                {
                    bool whole = run.First == 0 && run.Count == entry.Content.Commands.Count;
                    IDisposable budget = owner.ReserveRecording(whole ? 128 : 512 + (run.Count * 48L));
                    DrawList2D content;
                    try
                    {
                        content = whole ? entry.Content : new(entry.Content.Commands.Skip(run.First).Take(run.Count));
                    }
                    catch
                    {
                        budget.Dispose();
                        throw;
                    }

                    cached?.Budget.Dispose();
                    cached = new(entry.Content, entry.ContentRevision, run.Component, run.First, run.Count, run.Occurrence, content, ++_revision, budget);
                    _runs[key] = cached;
                }

                cached.SourceIndex = sourceIndex;
                cached.Lane = lane;
                lane.Runs.Add(cached);
                if (previous is null)
                {
                    _firstRun = cached;
                }
                else
                {
                    previous.Next = cached;
                }

                previous = cached;
            }

            if (selected is not null && _runs.TryGetValue((entry.Node, 0), out firstRun))
            {
                // A failed partial admission never advertises a complete cached selection.
                firstRun.SelectionCount = selected.Count;
            }
        }

        foreach ((DrawingNodeId2D Node, int Run) key in _runs.Keys.Where(key => !liveRuns.Contains(key)).ToArray())
        {
            _runs[key].Budget.Dispose();
            _runs.Remove(key);
        }

        foreach ((DrawingPipelineComponent2D Component, int Occurrence) key in _lanes.Keys.ToArray())
        {
            Lane lane = _lanes[key];
            if (lane.Runs.Count == 0)
            {
                lane.Owner.Release();
                _lanes.Remove(key);
            }
            else
            {
                // One reference per retained run, covered by its existing metadata reservation.
                lane.Runs.TrimExcess();
            }
        }

        _entryCount = entries.Count;
        _routingReady = true;
        RoutingBuildCount++;
    }

    private void ClearRouting(bool trim = false)
    {
        _routingReady = false;
        _firstRun = null;
        foreach (CachedRun run in _runs.Values)
        {
            run.Next = null;
            run.Lane = null;
        }

        foreach (Lane lane in _lanes.Values)
        {
            lane.Runs.Clear();
            if (trim)
            {
                lane.Runs.TrimExcess();
            }
        }
    }

    private Lane GetLane((DrawingPipelineComponent2D Component, int Occurrence) key)
    {
        if (!_lanes.TryGetValue(key, out Lane? lane))
        {
            GraphicsRendererStorage storage = owner.CreateIndependent();
            try
            {
                IDrawingSceneComponentState2D state = key.Component.CreateSceneState(storage, policy.Excluding(key.Component));
                storage.RetainedState = state;
                lane = new(storage, state);
                _lanes.Add(key, lane);
            }
            catch
            {
                storage.Release();
                throw;
            }
        }

        return lane;
    }

    private void Invalidate(DrawingNodeId2D node)
    {
        ClearRouting(true);
        foreach ((DrawingNodeId2D Node, int Run) key in _runs.Keys.Where(key => key.Node == node).ToArray())
        {
            _runs[key].Budget.Dispose();
            _runs.Remove(key);
        }
    }

    private void ClearRuns()
    {
        ClearRouting(true);
        foreach (CachedRun run in _runs.Values)
        {
            run.Budget.Dispose();
        }

        _runs.Clear();
    }

    private void ClearLanes()
    {
        foreach ((DrawingPipelineComponent2D Component, int Occurrence) key in _lanes.Keys.ToArray())
        {
            _lanes[key].Owner.Release();
            _lanes.Remove(key);
        }

        _active.Clear();
    }

    private sealed record Lane(GraphicsRendererStorage Owner, IDrawingSceneComponentState2D State)
    {
        internal List<CachedRun> Runs { get; } = [];
    }

    private sealed class RouteEntries(IReadOnlyList<DrawingSceneEntry2D> source, IReadOnlyList<CachedRun> runs) : IReadOnlyList<DrawingSceneEntry2D>
    {
        public int Count => runs.Count;

        public DrawingSceneEntry2D this[int index]
        {
            get
            {
                CachedRun run = runs[index];
                return source[run.SourceIndex] with { Content = run.Content, ContentRevision = run.Revision };
            }
        }

        public IEnumerator<DrawingSceneEntry2D> GetEnumerator()
        {
            for (int index = 0; index < Count; index++)
            {
                yield return this[index];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed record CachedRun(DrawList2D Source, ulong SourceRevision, DrawingPipelineComponent2D Component, int First, int Count, int Occurrence, DrawList2D Content, ulong Revision, IDisposable Budget)
    {
        internal int SelectionCount { get; set; }

        internal int SourceIndex { get; set; }

        internal Lane? Lane { get; set; }

        internal CachedRun? Next { get; set; }

        internal bool Selected { get; set; }
    }
}
