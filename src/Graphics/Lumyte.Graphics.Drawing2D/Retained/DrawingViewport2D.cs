namespace Lumyte.Graphics.Drawing2D;

/// <summary>A scene-owned scoped viewport, not an independent resource owner.</summary>
public sealed class DrawingViewport2D
{
    private readonly DrawingScene2D _scene;

    internal DrawingViewport2D(DrawingScene2D scene, DrawingNodeId2D node)
    {
        _scene = scene;
        Node = node;
    }

    /// <summary>Gets the viewport's scene node.</summary>
    public DrawingNodeId2D Node { get; }

    /// <summary>Inserts content with optional conservative local bounds.</summary>
    /// <param name="index">Ordered insertion index.</param>
    /// <param name="content">Immutable content.</param>
    /// <param name="localBounds">Conservative bounds, including stroke and effects; null disables culling.</param>
    /// <returns>The new scene node.</returns>
    public DrawingNodeId2D Insert(int index, DrawList2D content, Rect2D? localBounds = null) => _scene.InsertViewport(Node, index, content, localBounds);

    /// <summary>Resizes or repositions the viewport without deleting content.</summary>
    /// <param name="bounds">Finite nonnegative viewport rectangle.</param>
    public void SetBounds(Rect2D bounds) => _scene.SetViewportBounds(Node, bounds);

    /// <summary>Changes the camera.</summary>
    /// <param name="camera">Finite camera with positive zoom.</param>
    public void SetCamera(DrawingCamera2D camera) => _scene.SetViewportCamera(Node, camera);

    /// <summary>Changes the double precision placement.</summary>
    /// <param name="node">A direct child of this viewport.</param>
    /// <param name="offset">Finite world placement.</param>
    public void SetWorldOffset(DrawingNodeId2D node, DrawingOffset2D offset) => _scene.SetViewportOffset(Node, node, offset);

    /// <summary>Removes a direct child.</summary>
    /// <param name="node">The child.</param>
    public void Remove(DrawingNodeId2D node) => _scene.RemoveViewportChild(Node, node);

    /// <summary>Replaces content and its conservative bounds.</summary>
    /// <param name="node">The direct child.</param>
    /// <param name="content">Replacement content.</param>
    /// <param name="localBounds">Conservative bounds, or null.</param>
    public void ReplaceContent(DrawingNodeId2D node, DrawList2D content, Rect2D? localBounds = null) => _scene.ReplaceViewportContent(Node, node, content, localBounds);

    /// <summary>Queues asynchronous replacement while preserving the current content and placement.</summary>
    /// <remarks>The producer owns cancellation of shared work. Superseded, removed and disposed requests cannot publish. Completed commands are pinned until publication or discard.</remarks>
    /// <param name="node">The direct child, containing ready content or a caller-provided placeholder.</param>
    /// <param name="content">Asynchronous immutable commands; the producer must keep source resources valid until completion is consumed.</param>
    /// <param name="localBounds">Conservative replacement bounds.</param>
    public void QueueContent(DrawingNodeId2D node, Task<DrawList2D> content, Rect2D? localBounds = null) => _scene.QueueViewportContent(Node, node, content, localBounds);

    /// <summary>Publishes completed replacements on the scene owner; unfinished work never blocks this call.</summary>
    /// <remarks>Call outside a scene borrow. Failed or cancelled results preserve existing content and propagate once to the caller.</remarks>
    /// <returns>The number of published children.</returns>
    public int PublishPreparedContent() => _scene.PublishViewportContent(Node);
}
