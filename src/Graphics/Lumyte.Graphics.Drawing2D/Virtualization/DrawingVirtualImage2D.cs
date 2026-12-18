using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Retains a completed image until both cache ownership and every frame pin have ended.</summary>
/// <remarks>Return frame pins only after GPU reads have completed or are confirmed never submitted.</remarks>
public sealed class DrawingVirtualImage2D : IDisposable
{
    private readonly object _gate = new();
    private readonly DrawingImageBudget2D _budget;
    private readonly long _bytes;
    private int _references = 1;
    private bool _retired;

    internal DrawingVirtualImage2D(IGraphicsTexture image, DrawingImageBudget2D budget, long bytes)
    {
        Image = image;
        _budget = budget;
        _bytes = bytes;
    }

    /// <summary>Gets the conservative logical image charge.</summary>
    public long ChargedBytes => _bytes;

    /// <summary>Gets the borrowed completed image, valid while the owner or a frame pin remains alive.</summary>
    public IGraphicsTexture Image { get; }

    /// <summary>Acquires an independent frame pin while this entry is still in the cache.</summary>
    /// <returns>The idempotent pin to return after the frame's reads finish.</returns>
    public IDisposable Pin()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_retired, this);
            _references++;
            return new PinOwner(this);
        }
    }

    /// <summary>Retires the cache reference without releasing images still read by frames.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_retired)
            {
                return;
            }

            Release();
            _retired = true;
        }
    }

    internal bool BelongsTo(DrawingImageBudget2D budget)
    {
        lock (_gate)
        {
            return !_retired && ReferenceEquals(_budget, budget);
        }
    }

    private void Release()
    {
        if (_references == 1)
        {
            // A throwing backend disposal leaves the reference and charge intact.
            Image.Dispose();
            _budget.Return(_bytes);
        }

        _references--;
    }

    private sealed class PinOwner(DrawingVirtualImage2D image) : IDisposable
    {
        private bool _returned;

        public void Dispose()
        {
            lock (image._gate)
            {
                if (!_returned)
                {
                    image.Release();
                    _returned = true;
                }
            }
        }
    }
}
