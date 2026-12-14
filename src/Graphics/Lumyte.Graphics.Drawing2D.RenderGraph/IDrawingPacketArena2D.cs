namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Owns storage for a single packet stream type.</summary>
internal interface IDrawingPacketArena2D : IDisposable
{
    /// <summary>Releases fully idle storage without disturbing live packet ranges.</summary>
    void TrimSpare();
}
