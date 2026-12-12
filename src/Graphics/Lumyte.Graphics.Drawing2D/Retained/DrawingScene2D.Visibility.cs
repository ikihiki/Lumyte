namespace Lumyte.Graphics.Drawing2D;

/// <summary>Changes retained content visibility without invalidating preparation.</summary>
public sealed partial class DrawingScene2D
{
    /// <summary>Changes a content node's visibility while retaining its content and prepared assets.</summary>
    /// <param name="node">A content node; groups are not accepted.</param>
    /// <param name="visible">Whether the node participates in drawing and viewport visibility.</param>
    public void SetVisible(DrawingNodeId2D node, bool visible)
    {
        lock (_gate)
        {
            EnsureWritable();
            Node target = ResolveNonRoot(node);
            if (target.Content is null)
            {
                throw new ArgumentException("Visibility requires a content node.", nameof(node));
            }

            if (target.Visible != visible)
            {
                target.Visible = visible;
                target.PropertyRevision = ++_revision;
                if (!_planDirty)
                {
                    _entries[target.EntryIndex] = Entry(target);
                }
            }
        }
    }
}
