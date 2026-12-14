namespace Lumyte.Graphics.Drawing2D;

/// <summary>A short-lived read guard. Keep it alive until asynchronous renderer preparation finishes.</summary>
/// <remarks>All scene mutations are rejected until every borrow is disposed. Do not dispose concurrently with consumption.</remarks>
public sealed class DrawingSceneReadLease2D : IDisposable, IDrawingSceneSource2D
{
    private readonly DrawingScene2D _scene;
    private readonly ulong _revision;
    private readonly IReadOnlyList<DrawingSceneEntry2D> _entries;
    private readonly IDisposable? _lateImages;
    private bool _disposed;

    internal DrawingSceneReadLease2D(DrawingScene2D scene, ulong revision, IReadOnlyList<DrawingSceneEntry2D> entries, bool checkLateImages)
    {
        _scene = scene;
        _revision = revision;
        _entries = entries;

        // Node leases cover resources that were known when the content was inserted.
        // A later image registration can introduce a read guard on existing content.
        if (checkLateImages)
        {
            _lateImages = ImageResourceRegistry2D.RetainImages(entries.Select(entry => entry.Content));
        }
    }

    /// <summary>Gets the captured scene revision while the lease is alive.</summary>
    public ulong Revision
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _revision;
        }
    }

    /// <inheritdoc/>
    IReadOnlyList<DrawingSceneEntry2D> IDrawingSceneSource2D.Entries
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _entries;
        }
    }

    internal DrawingScene2D Scene => _scene;

    /// <summary>Releases the read guard. Previously obtained views must no longer be consumed.</summary>
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            try
            {
                _lateImages?.Dispose();
            }
            finally
            {
                _scene.ReleaseBorrow();
            }
        }
    }
}
