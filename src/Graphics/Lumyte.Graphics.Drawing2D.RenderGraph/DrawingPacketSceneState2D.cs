using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

// Batches ordinary prepared distance-image and path recordings. No glyph identity, generation or texture ownership.
internal sealed class DrawingPacketSceneState2D : IDrawingSceneComponentState2D
{
    private readonly GraphicsRendererStorage _owner;
    private readonly GraphicsRendererStorage _batchOwner;
    private readonly IDrawingSceneComponentState2D _batchGeometry;
    private readonly IDrawingSceneComponentState2D _batchStandard;
    private readonly IDrawingSceneComponentState2D _standard;
    private readonly DrawingScene2D _batchScene = new();
    private readonly List<Batch> _batches = [];
    private readonly Dictionary<(int Group, int Occurrence), Batch> _batchGroups = [];
    private readonly Dictionary<int, int> _batchOccurrences = [];
    private readonly Dictionary<DrawingNodeId2D, int> _nodeGroups = [];
    private readonly HashSet<DrawingNodeId2D> _visibleNodes = [];
    private readonly HashSet<DrawingNodeId2D> _selectedNodes = [];
    private WeakReference<GraphicsPipelineBuilder>? _builder;
    private long _cpuBytes;
    private ulong _revision;
    private long _batchBuilds;
    private long _placementUpdates;
    private int _nextBatchGroup;

    internal DrawingPacketSceneState2D(GraphicsRendererStorage owner, DrawingComponentPolicy2D policy)
    {
        _owner = owner;
        _batchOwner = owner.CreateIndependent();
        DrawingComponentPolicy2D fallback = policy.Excluding(DrawingPipelineComponents2D.PreparedContent);
        _batchGeometry = fallback.Fallback.CreateSceneState(_batchOwner, fallback);
        _batchStandard = new DrawingRasterCacheSceneState2D(_batchOwner, _batchGeometry, cacheable: command => DrawingRasterCacheSceneState2D.SolidGeometry(command) || command is FillRectCommand2D { Paint.Root: DistanceFieldPaintNode2D { ImmutableSource: true } });
        _standard = fallback.Fallback.CreateSceneState(owner, fallback);
    }

    public void Dispose()
    {
        _standard.Dispose();
        _batchStandard.Dispose();
        _batchOwner.Release();
        ClearBatches();
        _batchScene.Dispose();
    }

    public void Recorded(IGraphicsCommandBuffer commands)
    {
        _batchStandard.Recorded(commands);
        _standard.Recorded(commands);
    }

    public bool Complete(IGraphicsCommandBuffer commands)
    {
        _standard.Complete(commands);
        return _batchStandard.Complete(commands);
    }

    public void Append(GraphicsPipelineBuilder builder, DrawingComponentScene2D source, DrawingTarget2D target, DrawingPipelineResources2D resources, DeviceCaps caps, CancellationToken token, Predicate<DrawingSceneEntry2D>? select = null)
    {
        if (_builder is null || !_builder.TryGetTarget(out GraphicsPipelineBuilder? previous) || !ReferenceEquals(previous, builder))
        {
            _builder = new(builder);
            _batchOccurrences.Clear();
            _visibleNodes.Clear();
            _visibleNodes.UnionWith(source.Entries.Where(entry => entry.Visible).Select(entry => entry.Node));
            foreach (Batch batch in _batches)
            {
                batch.Visible = false;
            }

            var live = source.Entries.Select(entry => entry.Node).ToHashSet();
            foreach (DrawingNodeId2D node in _nodeGroups.Keys.Where(node => !live.Contains(node)).ToArray())
            {
                _nodeGroups.Remove(node);
            }

            var groups = _nodeGroups.Values.ToHashSet();
            foreach (Batch removed in _batchGroups.Where(pair => !groups.Contains(pair.Key.Group)).Select(pair => pair.Value).ToArray())
            {
                RemoveBatch(removed);
            }
        }

        AppendImages(builder, source, target, resources, caps, token, select);
    }

    private static bool PreparedImage(DrawingCommand2D command) => command is FillRectCommand2D { Paint.Root: DistanceFieldPaintNode2D };

    private static bool CanPlace(DrawingSceneEntry2D[] entries, Func<DrawingCommand2D, bool> supported)
    {
        DrawingSceneEntry2D first = entries[0];
        return first.ViewportCamera is not null && entries.All(entry => entry.WorldOffset is not null
            && entry.LocalGeometryTransform is not null && entry.CameraTransform is not null
            && entry.GeometryClip is null && entry.Content.Commands.All(supported) && entry.ViewportBounds == first.ViewportBounds
            && entry.ViewportTransform == first.ViewportTransform && entry.ViewportCamera == first.ViewportCamera
            && (entry.FixedGeometryClips ?? []).SequenceEqual(first.FixedGeometryClips ?? []));
    }

    private static bool SameMembers(DrawingSceneEntry2D[] first, DrawingSceneEntry2D[] second, bool placed)
    {
        if (first.Length != second.Length)
        {
            return false;
        }

        for (int index = 0; index < first.Length; index++)
        {
            DrawingSceneEntry2D a = first[index], b = second[index];
            if (a.Node != b.Node || a.ContentRevision != b.ContentRevision
                || (placed ? a.WorldOffset != b.WorldOffset || a.LocalGeometryTransform != b.LocalGeometryTransform
                    || !(a.FixedGeometryClips ?? []).SequenceEqual(b.FixedGeometryClips ?? [])
                    : a.Transform != b.Transform || !a.Clips.SequenceEqual(b.Clips)))
            {
                return false;
            }
        }

        return true;
    }

    private void AppendImages(GraphicsPipelineBuilder builder, DrawingComponentScene2D source, DrawingTarget2D target, DrawingPipelineResources2D resources, DeviceCaps caps, CancellationToken token, Predicate<DrawingSceneEntry2D>? select)
    {
        DrawingSceneEntry2D[] members = source.Entries.Where(entry => entry.Visible && (select is null || select(entry))).ToArray();
        if (members.Length == 0)
        {
            return;
        }

        var selected = new List<Batch>();
        int[] groups = GroupMembers(members);
        for (int first = 0; first < members.Length;)
        {
            // Keep contiguous retained cohorts in painter order; new labels join their neighbors.
            int group = groups[first];
            int end = first + 1;
            while (end < members.Length && groups[end] == group)
            {
                end++;
            }

            int occurrence = _batchOccurrences.GetValueOrDefault(group);
            _batchOccurrences[group] = occurrence + 1;
            if (!_batchGroups.TryGetValue((group, occurrence), out Batch? batch))
            {
                batch = new(_batchScene.Insert(_batchScene.Root, _batches.Count, new DrawList2D([])));
                _batches.Add(batch);
                _batchGroups.Add((group, occurrence), batch);
            }

            if (!PrepareBatch(batch, members[first..end]))
            {
                _standard.Append(builder, source, target, resources, caps, token, select);
                return;
            }

            selected.Add(batch);
            first = end;
        }

        var nodes = selected.Select(batch => batch.Node).ToHashSet();
        DrawingSceneEntry2D[] entries = selected.Concat(_batches.Where(batch => !nodes.Contains(batch.Node))).Select(item => item.VisibleEntry is { } entry
            ? entry with { Visible = item.Visible }
            : new DrawingSceneEntry2D(item.Node, new DrawList2D([]), Matrix3x2.Identity, [], item.Revision, item.Revision, false)).ToArray();
        _batchStandard.Append(builder, new(_batchScene, entries), target, resources, caps, token, entry => nodes.Contains(entry.Node));
    }

    private int[] GroupMembers(DrawingSceneEntry2D[] members)
    {
        int[] groups = new int[members.Length];
        int previous = -1;
        for (int index = 0; index < members.Length; index++)
        {
            if (!_nodeGroups.TryGetValue(members[index].Node, out int group))
            {
                group = previous;
                for (int next = index + 1; group < 0 && next < members.Length; next++)
                {
                    if (_nodeGroups.TryGetValue(members[next].Node, out int following))
                    {
                        group = following;
                    }
                }

                if (group < 0)
                {
                    group = _nextBatchGroup++;
                }

                _nodeGroups[members[index].Node] = group;
            }

            groups[index] = previous = group;
        }

        int size = Math.Max(128, (members.Length + 7) / 8);
        int ranges = 0;
        for (int first = 0; first < members.Length;)
        {
            int end = first + 1;
            while (end < members.Length && groups[end] == groups[first])
            {
                end++;
            }

            for (int split = first + size; split < end; split += size)
            {
                int group = _nextBatchGroup++;
                for (int index = split; index < Math.Min(end, split + size); index++)
                {
                    groups[index] = group;
                    _nodeGroups[members[index].Node] = group;
                }
            }

            ranges += (end - first + size - 1) / size;
            first = end;
        }

        // Reordering may fragment old cohorts. Bound graph invocations before rebuilding their partitions.
        if (ranges > 8)
        {
            for (int first = 0; first < members.Length; first += size)
            {
                int group = _nextBatchGroup++;
                for (int index = first; index < Math.Min(members.Length, first + size); index++)
                {
                    groups[index] = group;
                    _nodeGroups[members[index].Node] = group;
                }
            }
        }

        return groups;
    }

    private bool PrepareBatch(Batch batch, DrawingSceneEntry2D[] members)
    {
        bool placed = CanPlace(members, PreparedImage);
        if (batch.Placed != placed || !SameMembers(batch.Members, members, placed))
        {
            ReleaseBatch(batch);
            long bytes = 512L + members.Sum(entry => entry.Content.Commands.Count * 192L);
            if (bytes > (64 * 1024 * 1024L) - _cpuBytes || TryReserve(bytes) is not { } budget)
            {
                return false;
            }

            _cpuBytes += bytes;
            try
            {
                var commands = new List<DrawingCommand2D>();
                DrawingOffset2D anchor = members[0].WorldOffset ?? default;
                foreach (DrawingSceneEntry2D entry in members)
                {
                    Matrix3x2 transform = entry.Transform;
                    if (placed)
                    {
                        DrawingOffset2D offset = entry.WorldOffset!.Value;
                        transform = entry.LocalGeometryTransform!.Value * Matrix3x2.CreateTranslation((float)(offset.X - anchor.X), (float)(offset.Y - anchor.Y));
                    }

                    commands.AddRange(Renderer2D.TransformPages([entry.Content], transform, placed ? [] : entry.Clips).Commands);
                }

                batch.Content = new(commands) { RetainedResourceSources = members.Select(entry => entry.Content).ToArray() };
                batch.Members = members;
                batch.Placed = placed;
                batch.Revision = ++_revision;
                batch.Bytes = bytes;
                batch.Budget = budget;
                _batchBuilds++;
            }
            catch
            {
                _cpuBytes -= bytes;
                budget.Dispose();
                throw;
            }
        }

        DrawingSceneEntry2D first = members[0];
        Matrix3x2 placement = placed ? first.CameraTransform!.Value : Matrix3x2.Identity;
        if (batch.VisibleEntry is { } previousEntry && previousEntry.Transform != placement)
        {
            _placementUpdates++;
        }

        batch.Visible = true;
        batch.VisibleEntry = new(batch.Node, batch.Content!, placement, placed ? first.Clips : [], batch.Revision, first.PropertyRevision, ViewportBounds: placed ? first.ViewportBounds : null, CameraTransform: placed ? placement : null, ViewportTransform: placed ? first.ViewportTransform : null, FixedGeometryClips: placed ? first.FixedGeometryClips : null);
        return true;
    }

    private void ReleaseBatch(Batch batch)
    {
        batch.Budget?.Dispose();
        _cpuBytes -= batch.Bytes;
        batch.Budget = null;
        batch.Bytes = 0;
        batch.Members = [];
        batch.Content = null;
        batch.VisibleEntry = null;
        batch.Visible = false;
    }

    private IDisposable? TryReserve(long bytes)
    {
        try
        {
            return _owner.ReserveRecording(bytes);
        }
        catch (InvalidOperationException error) when (GraphicsResidentBudget.IsExceeded(error))
        {
            return null;
        }
    }

    private void RemoveBatch(Batch batch)
    {
        ReleaseBatch(batch);
        _batchScene.Remove(batch.Node);
        _batches.Remove(batch);
        foreach ((int Group, int Occurrence) key in _batchGroups.Where(pair => ReferenceEquals(pair.Value, batch)).Select(pair => pair.Key).ToArray())
        {
            _batchGroups.Remove(key);
        }
    }

    private void ClearBatches()
    {
        foreach (Batch batch in _batches)
        {
            ReleaseBatch(batch);
            _batchScene.Remove(batch.Node);
        }

        _batches.Clear();
        _batchGroups.Clear();
        _nodeGroups.Clear();
        _nextBatchGroup = 0;
    }

    private sealed class Batch(DrawingNodeId2D node)
    {
        internal DrawingNodeId2D Node { get; } = node;

        internal DrawingSceneEntry2D[] Members { get; set; } = [];

        internal DrawList2D? Content { get; set; }

        internal DrawingSceneEntry2D? VisibleEntry { get; set; }

        internal bool Placed { get; set; }

        internal ulong Revision { get; set; }

        internal long Bytes { get; set; }

        internal IDisposable? Budget { get; set; }

        internal bool Visible { get; set; }
    }
}
