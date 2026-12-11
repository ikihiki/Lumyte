namespace Lumyte.Graphics.Drawing2D;

/// <summary>Retains externally owned immutable resource regions until their consumers retire.</summary>
public interface IDrawingResourceLeaseSource2D
{
    /// <summary>Acquires an independent lease protecting native resources and their immutable content.</summary>
    /// <returns>An idempotently disposable lease.</returns>
    IDisposable Retain();
}
