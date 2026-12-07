namespace Lumyte.Graphics.Drawing2D;

/// <summary>Pins a shared local CPU preparation request, independently of any frame or viewport.</summary>
public sealed class DrawingPreparationTicket2D : IDisposable
{
    private readonly Func<DrawingPreparationProgress2D> _progress;
    private Action? _release;

    internal DrawingPreparationTicket2D(Func<DrawingPreparationProgress2D> progress, Action release)
    {
        _progress = progress;
        _release = release;
    }

    /// <summary>Gets the latest immutable analysis state; readiness does not imply GPU completion.</summary>
    public DrawingPreparationProgress2D Progress
    {
        get
        {
            ObjectDisposedException.ThrowIf(_release is null, this);
            return _progress();
        }
    }

    /// <summary>Releases this request without invalidating another instance's shared content.</summary>
    public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
}
