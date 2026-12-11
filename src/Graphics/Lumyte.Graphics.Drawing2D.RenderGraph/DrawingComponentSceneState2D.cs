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

        var entries = new Dictionary<Lane, List<DrawingSceneEntry2D>>();
        var tape = new List<(Lane Lane, DrawingNodeId2D Node)>();
        var liveRuns = new HashSet<(DrawingNodeId2D Node, int Run)>();
        foreach (DrawingSceneEntry2D entry in source.Entries)
        {
            token.ThrowIfCancellationRequested();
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
                    || cached.First != run.First || cached.Count != run.Count)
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

                if (!entries.TryGetValue(lane, out List<DrawingSceneEntry2D>? laneEntries))
                {
                    entries.Add(lane, laneEntries = []);
                }

                laneEntries.Add(entry with { Content = cached.Content, ContentRevision = cached.Revision });
                if (entry.Visible && (select is null || select(entry)))
                {
                    tape.Add((lane, entry.Node));
                }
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

        foreach ((DrawingPipelineComponent2D Component, int Occurrence) key in _lanes.Keys.Where(key => !entries.ContainsKey(_lanes[key])).ToArray())
        {
            _lanes[key].Owner.Release();
            _lanes.Remove(key);
        }

        ClearTarget(builder, target);
        var sources = entries.ToDictionary(pair => pair.Key, pair => new DrawingComponentScene2D(source.Scene, pair.Value));
        for (int first = 0; first < tape.Count;)
        {
            Lane lane = tape[first].Lane;
            var nodes = new HashSet<DrawingNodeId2D>();
            do
            {
                nodes.Add(tape[first++].Node);
            }
            while (first < tape.Count && ReferenceEquals(tape[first].Lane, lane));

            _active.Add(lane);
            lane.State.Append(builder, sources[lane], target with { LoadOp = AttachmentLoadOp.Load }, resources, capabilities, token, entry => nodes.Contains(entry.Node));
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
        foreach ((DrawingNodeId2D Node, int Run) key in _runs.Keys.Where(key => key.Node == node).ToArray())
        {
            _runs[key].Budget.Dispose();
            _runs.Remove(key);
        }
    }

    private void ClearRuns()
    {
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

    private sealed record Lane(GraphicsRendererStorage Owner, IDrawingSceneComponentState2D State);

    private sealed record CachedRun(DrawList2D Source, ulong SourceRevision, DrawingPipelineComponent2D Component, int First, int Count, int Occurrence, DrawList2D Content, ulong Revision, IDisposable Budget)
    {
        internal int SelectionCount { get; set; }
    }
}
