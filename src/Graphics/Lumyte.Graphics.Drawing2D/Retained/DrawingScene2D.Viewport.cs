using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Scoped camera placement within the scene.</summary>
public sealed partial class DrawingScene2D
{
    /// <summary>Gets the number of spatial tree branches tested by the latest viewport query.</summary>
    public long ViewportQueryVisits { get; private set; }

    internal long ViewportIndexBuilds { get; private set; }

    /// <summary>Adds a clipped viewport to the ordered scene. Nested viewports are unsupported.</summary>
    /// <param name="parent">An ordinary scene group.</param>
    /// <param name="index">Ordered insertion index.</param>
    /// <param name="bounds">Viewport rectangle in parent coordinates.</param>
    /// <returns>A scene-owned viewport handle.</returns>
    public DrawingViewport2D AddViewport(DrawingNodeId2D parent, int index, Rect2D bounds)
    {
        lock (_gate)
        {
            EnsureWritable();
            ModelValidation2D.Rectangle(bounds, nameof(bounds));
            Node destination = Resolve(parent);
            for (Node? ancestor = destination; ancestor is not null; ancestor = ancestor.Parent)
            {
                if (ancestor.Viewport is not null)
                {
                    throw new NotSupportedException("Nested viewports are not supported.");
                }
            }

            if (!Matrix3x2.Invert(World(destination), out Matrix3x2 inverse))
            {
                throw new ArgumentException("Viewport ancestors must be invertible.", nameof(parent));
            }

            ModelValidation2D.Matrix(inverse, nameof(parent));
            DrawingNodeId2D id = Add(parent, index, null);
            Resolve(id).Viewport = new(bounds);
            return new(this, id);
        }
    }

    internal DrawingNodeId2D InsertViewport(DrawingNodeId2D viewport, int index, DrawList2D content, Rect2D? bounds)
    {
        lock (_gate)
        {
            EnsureWritable();
            _ = RequireViewport(viewport);
            if (bounds is { } rect)
            {
                ModelValidation2D.Rectangle(rect, nameof(bounds));
            }

            DrawingNodeId2D id = Insert(viewport, index, content);
            Resolve(id).Bounds = bounds;
            return id;
        }
    }

    internal void SetViewportBounds(DrawingNodeId2D viewport, Rect2D bounds)
    {
        ModelValidation2D.Rectangle(bounds, nameof(bounds));
        lock (_gate)
        {
            EnsureWritable();
            Node node = Resolve(viewport);
            ViewportState state = RequireViewport(viewport);
            if (state.Bounds == bounds)
            {
                return;
            }

            Path2D clip = ModelValidation2D.RectanglePath(bounds);
            foreach (Node child in node.Children)
            {
                ValidateViewportPlacement(child.Local, child.Offset, state.Camera, bounds, World(node));
            }

            state.Bounds = bounds;
            state.Clip = clip;
            DirtyViewport(node);
        }
    }

    internal void SetViewportCamera(DrawingNodeId2D viewport, DrawingCamera2D camera)
    {
        if (!double.IsFinite(camera.OriginX) || !double.IsFinite(camera.OriginY) || !double.IsFinite(camera.Zoom) || camera.Zoom <= 0 || !float.IsFinite((float)camera.Zoom) || (float)camera.Zoom <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(camera));
        }

        lock (_gate)
        {
            EnsureWritable();
            ViewportState state = RequireViewport(viewport);
            if (state.Camera == camera)
            {
                return;
            }

            Node node = Resolve(viewport);
            foreach (Node child in node.Children)
            {
                ValidateViewportPlacement(child.Local, child.Offset, camera, state.Bounds, World(node));
            }

            state.Camera = camera;
            DirtyViewport(Resolve(viewport));
        }
    }

    internal void SetViewportOffset(DrawingNodeId2D viewport, DrawingNodeId2D node, DrawingOffset2D offset)
    {
        if (!double.IsFinite(offset.X) || !double.IsFinite(offset.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }

        lock (_gate)
        {
            EnsureWritable();
            Node child = RequireChild(viewport, node);
            if (child.Offset == offset)
            {
                return;
            }

            ViewportState state = RequireViewport(viewport);
            ValidateViewportPlacement(child.Local, offset, state.Camera, state.Bounds, World(Resolve(viewport)));
            state.IndexDirty = true;
            child.Offset = offset;
            DirtyViewport(Resolve(viewport));
        }
    }

    internal void RemoveViewportChild(DrawingNodeId2D viewport, DrawingNodeId2D node)
    {
        lock (_gate)
        {
            EnsureWritable();
            _ = RequireChild(viewport, node);
            Remove(node);
        }
    }

    internal void ReplaceViewportContent(DrawingNodeId2D viewport, DrawingNodeId2D node, DrawList2D content, Rect2D? bounds)
    {
        lock (_gate)
        {
            EnsureWritable();
            Node child = RequireChild(viewport, node);
            if (bounds is { } rect)
            {
                ModelValidation2D.Rectangle(rect, nameof(bounds));
            }

            ReplaceContent(node, content);
            child.Bounds = bounds;
            InvalidateViewportIndex(child.Parent);
            DirtyViewport(Resolve(viewport));
        }
    }

    private static void ValidateViewportPlacement(Matrix3x2 local, DrawingOffset2D offset, DrawingCamera2D camera, Rect2D bounds, Matrix3x2 parentWorld)
    {
        if (bounds.Width == 0 || bounds.Height == 0)
        {
            return;
        }

        double x = (((offset.X - camera.OriginX) + local.M31) * camera.Zoom) + bounds.X;
        double y = (((offset.Y - camera.OriginY) + local.M32) * camera.Zoom) + bounds.Y;
        local.M31 = 0;
        local.M32 = 0;
        Matrix3x2 placement = local * new Matrix3x2((float)camera.Zoom, 0, 0, (float)camera.Zoom, (float)x, (float)y) * parentWorld;
        ModelValidation2D.Matrix(placement, nameof(camera));
        if (local.GetDeterminant() != 0)
        {
            if (!Matrix3x2.Invert(placement, out Matrix3x2 inverse))
            {
                throw new ArgumentOutOfRangeException(nameof(camera), "Scoped placement must have a representable inverse.");
            }

            ModelValidation2D.Matrix(inverse, nameof(camera));
        }
    }

    private static SpatialBranch? BuildSpatial(List<SpatialBranch> leaves, int start, int count)
    {
        if (count == 0)
        {
            return null;
        }

        if (count == 1)
        {
            return leaves[start];
        }

        leaves.Sort(start, count, Comparer<SpatialBranch>.Create((a, b) => a.MinX.CompareTo(b.MinX)));
        int half = count / 2;
        SpatialBranch left = BuildSpatial(leaves, start, half)!;
        SpatialBranch right = BuildSpatial(leaves, start + half, count - half)!;
        return new(Math.Min(left.MinX, right.MinX), Math.Min(left.MinY, right.MinY), Math.Max(left.MaxX, right.MaxX), Math.Max(left.MaxY, right.MaxY), default) { Left = left, Right = right };
    }

    private static void InvalidateViewportIndex(Node? viewport)
    {
        if (viewport?.Viewport is { } state)
        {
            state.IndexDirty = true;
        }
    }

    private static IReadOnlyList<DrawingSceneClip2D> ViewportClips(Node viewport, ViewportState state)
    {
        if (!ReferenceEquals(state.InheritedClips, viewport.WorldClips) || !ReferenceEquals(state.ClipSource, state.Clip) || state.ClipTransform != viewport.World)
        {
            state.WorldClips = Array.AsReadOnly(viewport.WorldClips.Append(new DrawingSceneClip2D(state.Clip, FillRule2D.NonZero, viewport.World)).ToArray());
            state.InheritedClips = viewport.WorldClips;
            state.ClipSource = state.Clip;
            state.ClipTransform = viewport.World;
        }

        return state.WorldClips;
    }

    private void DirtyViewport(Node viewport)
    {
        viewport.PropertyRevision = ++_revision;
        viewport.Viewport!.QueryDirty = true;
        _planDirty = true;
    }

    private ViewportState RequireViewport(DrawingNodeId2D node) => Resolve(node).Viewport ?? throw new ArgumentException("Not a viewport.", nameof(node));

    private Node RequireChild(DrawingNodeId2D viewport, DrawingNodeId2D node)
    {
        _ = RequireViewport(viewport);
        Node child = Resolve(node);
        if (child.Parent?.Id != viewport)
        {
            throw new ArgumentException("The node is not a direct viewport child.", nameof(node));
        }

        return child;
    }

    private DrawingSceneEntry2D ViewportEntry(Node node)
    {
        Node? viewport = node.Parent;
        if (viewport?.Viewport is not { } state)
        {
            // Descendant transforms within a virtual scope are deliberately rejected.
            for (Node? ancestor = viewport; ancestor is not null; ancestor = ancestor.Parent)
            {
                if (ancestor.Viewport is not null)
                {
                    throw new NotSupportedException("Viewport content must be a direct child.");
                }
            }

            return new(node.Id, node.Content!, node.World, node.WorldClips, node.ContentRevision, node.PropertyRevision);
        }

        DrawingCamera2D camera = state.Camera;
        Rect2D bounds = state.Bounds;
        Matrix3x2 local = node.Local;
        double x = (((node.Offset.X - camera.OriginX) + local.M31) * camera.Zoom) + bounds.X;
        double y = (((node.Offset.Y - camera.OriginY) + local.M32) * camera.Zoom) + bounds.Y;
        local.M31 = 0;
        local.M32 = 0;
        bool visible = bounds.Width > 0 && bounds.Height > 0 && state.Candidates.Contains(node.Id);
        Matrix3x2 transform = Matrix3x2.Identity;
        if (visible)
        {
            transform = local * new Matrix3x2((float)camera.Zoom, 0, 0, (float)camera.Zoom, (float)x, (float)y) * viewport.World;
            ModelValidation2D.Matrix(transform, nameof(camera));
        }

        if (!visible)
        {
            return new(node.Id, node.Content!, Matrix3x2.Identity, [], node.ContentRevision, Math.Max(node.PropertyRevision, viewport.PropertyRevision), false);
        }

        IReadOnlyList<DrawingSceneClip2D> clips = ViewportClips(viewport, state);
        if (node.Clip is not null)
        {
            clips = clips.Append(new DrawingSceneClip2D(node.Clip, node.Rule, transform)).ToArray();
        }

        Matrix3x2 world = viewport.World;
        Matrix3x2 cameraTransform = new Matrix3x2((float)camera.Zoom, 0, 0, (float)camera.Zoom, (float)x, (float)y) * world;
        return new(node.Id, node.Content!, transform, clips, node.ContentRevision, Math.Max(node.PropertyRevision, viewport.PropertyRevision), visible, node.Bounds, state.Bounds, local, cameraTransform, world, node.Clip, node.Rule, viewport.WorldClips, new(node.Offset.X + node.Local.M31, node.Offset.Y + node.Local.M32), camera);
    }

    private void QueryViewport(Node node, ViewportState state)
    {
        if (!state.IndexDirty && !state.QueryDirty)
        {
            return;
        }

        if (state.IndexDirty)
        {
            state.Unbounded.Clear();
            var leaves = new List<SpatialBranch>();
            foreach (Node child in node.Children)
            {
                if (child.Bounds is not { } bounds)
                {
                    state.Unbounded.Add(child.Id);
                    continue;
                }

                double minX = double.PositiveInfinity, minY = double.PositiveInfinity;
                double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
                foreach (Vector2 point in new Vector2[] { new(bounds.X, bounds.Y), new(bounds.X + bounds.Width, bounds.Y), new(bounds.X, bounds.Y + bounds.Height), new(bounds.X + bounds.Width, bounds.Y + bounds.Height) })
                {
                    double localX = ((double)point.X * child.Local.M11) + ((double)point.Y * child.Local.M21) + child.Local.M31;
                    double localY = ((double)point.X * child.Local.M12) + ((double)point.Y * child.Local.M22) + child.Local.M32;
                    double x = child.Offset.X + localX, y = child.Offset.Y + localY;
                    minX = Math.Min(minX, double.BitDecrement(x));
                    minY = Math.Min(minY, double.BitDecrement(y));
                    maxX = Math.Max(maxX, double.BitIncrement(x));
                    maxY = Math.Max(maxY, double.BitIncrement(y));
                }

                leaves.Add(new(minX, minY, maxX, maxY, child.Id));
            }

            state.Index = BuildSpatial(leaves, 0, leaves.Count);
            state.IndexDirty = false;
            ViewportIndexBuilds++;
        }

        state.Candidates.Clear();
        state.Candidates.UnionWith(state.Unbounded);
        DrawingCamera2D camera = state.Camera;
        double margin = (1 + (Math.Max(state.Bounds.Width, state.Bounds.Height) * 0.000001)) / camera.Zoom;
        double left = double.BitDecrement(camera.OriginX - margin);
        double top = double.BitDecrement(camera.OriginY - margin);
        double right = double.BitIncrement(camera.OriginX + (state.Bounds.Width / camera.Zoom) + margin);
        double bottom = double.BitIncrement(camera.OriginY + (state.Bounds.Height / camera.Zoom) + margin);
        ViewportQueryVisits = 0;
        var pending = new Stack<SpatialBranch>();
        if (state.Index is { } root)
        {
            pending.Push(root);
        }

        while (pending.TryPop(out SpatialBranch? branch))
        {
            ViewportQueryVisits++;
            if (branch.MaxX < left || branch.MinX > right || branch.MaxY < top || branch.MinY > bottom)
            {
                continue;
            }

            if (branch.Left is null)
            {
                state.Candidates.Add(branch.Node);
            }
            else
            {
                pending.Push(branch.Left);
                pending.Push(branch.Right!);
            }
        }

        state.QueryDirty = false;
    }

    private sealed class SpatialBranch(double minX, double minY, double maxX, double maxY, DrawingNodeId2D node)
    {
        internal double MinX { get; } = minX;

        internal double MinY { get; } = minY;

        internal double MaxX { get; } = maxX;

        internal double MaxY { get; } = maxY;

        internal DrawingNodeId2D Node { get; } = node;

        internal SpatialBranch? Left { get; init; }

        internal SpatialBranch? Right { get; init; }
    }

    private sealed class ViewportState(Rect2D bounds)
    {
        internal bool IndexDirty { get; set; } = true;

        internal bool QueryDirty { get; set; } = true;

        internal IReadOnlyList<DrawingSceneClip2D>? InheritedClips { get; set; }

        internal IReadOnlyList<DrawingSceneClip2D> WorldClips { get; set; } = [];

        internal Path2D? ClipSource { get; set; }

        internal Matrix3x2 ClipTransform { get; set; }

        internal SpatialBranch? Index { get; set; }

        internal HashSet<DrawingNodeId2D> Unbounded { get; } = [];

        internal HashSet<DrawingNodeId2D> Candidates { get; } = [];

        internal Rect2D Bounds { get; set; } = bounds;

        internal Path2D Clip { get; set; } = ModelValidation2D.RectanglePath(bounds);

        internal DrawingCamera2D Camera { get; set; } = new(0, 0, 1);
    }
}
