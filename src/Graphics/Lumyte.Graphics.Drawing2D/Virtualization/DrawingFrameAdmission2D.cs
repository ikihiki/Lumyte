namespace Lumyte.Graphics.Drawing2D;

/// <summary>Provides one bounded submission credit from foreground presentation to a serialized image worker.</summary>
public sealed class DrawingFrameAdmission2D : IDisposable
{
    private readonly object _gate = new();
    private TaskCompletionSource? _pending;
    private bool _credit;
    private bool _waiting;
    private bool _disposed;

    /// <summary>Waits for one foreground submission without blocking an owner thread.</summary>
    /// <param name="cancellationToken">Cancels obsolete image work.</param>
    /// <returns>One consumed credit; concurrent unfinished consumers are rejected.</returns>
    public Task WaitAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_waiting)
            {
                throw new InvalidOperationException("A frame admission clock has one serialized consumer.");
            }

            if (_credit)
            {
                _credit = false;
                return Task.CompletedTask;
            }

            _waiting = true;
            var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending = pending;
            return WaitCoreAsync(pending, cancellationToken);
        }
    }

    /// <summary>Publishes at most one credit; submission is not treated as GPU read completion.</summary>
    public void OnSubmitted()
    {
        TaskCompletionSource? pending;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            pending = _pending;
            _pending = null;
            if (pending is null)
            {
                _credit = true;
            }
        }

        pending?.TrySetResult();
    }

    /// <summary>Stops admission and wakes an outstanding consumer without authorizing resource retirement.</summary>
    public void Dispose()
    {
        TaskCompletionSource? pending;
        lock (_gate)
        {
            _disposed = true;
            pending = _pending;
            _pending = null;
            _credit = false;
        }

        pending?.TrySetCanceled();
    }

    private async Task WaitCoreAsync(TaskCompletionSource pending, CancellationToken cancellationToken)
    {
        try
        {
            await pending.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_pending, pending))
                {
                    _pending = null;
                }

                _waiting = false;
            }
        }
    }
}
