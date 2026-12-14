namespace Lumyte.Graphics.Drawing2D;

/// <summary>Records reusable ordinary drawing packets without glyph-specific input.</summary>
public abstract partial class DrawingCanvas2D
{
    /// <summary>References an active immutable packet at the current transform and clip.</summary>
    /// <param name="store">The store owning the active registration.</param>
    /// <param name="id">The process-unique packet identity.</param>
    public void DrawPacket(DrawingPacketStore2D store, DrawingPacketId2D id)
    {
        ArgumentNullException.ThrowIfNull(store);
        DrawContent(store.Resolve(id));
    }
}
