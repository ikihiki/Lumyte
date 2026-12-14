using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Graphics.Text;

/// <summary>Keeps the packets of a text drawing alive independently of cache turnover.</summary>
/// <remarks>Dispose after inserting the commands into a scene, or after the last direct consumer has finished.
/// A scene acquires its own references when accepting the commands.</remarks>
public sealed class TextDrawingLease2D : IDisposable
{
    private readonly DrawList2D _content;
    private IDisposable? _lease;

    internal TextDrawingLease2D(DrawList2D content)
    {
        _content = content;
        _lease = DrawingPacketStore2D.Retain([content]);
    }

    /// <summary>Gets the commands protected by this lease.</summary>
    public DrawList2D Content
    {
        get
        {
            ObjectDisposedException.ThrowIf(_lease is null, this);
            return _content;
        }
    }

    /// <summary>Releases this consumer's references to the drawing packets.</summary>
    public void Dispose() => Interlocked.Exchange(ref _lease, null)?.Dispose();
}
