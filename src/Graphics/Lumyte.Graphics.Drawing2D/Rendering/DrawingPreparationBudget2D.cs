using System.Diagnostics;

namespace Lumyte.Graphics.Drawing2D;

// A single preparation task runs only until its next cooperative checkpoint.
// The frame owner awaits Yielded before recording any GPU work.
internal sealed class DrawingPreparationBudget2D : IDisposable
{
    private readonly CancellationTokenSource _cancellation = new();
    private TaskCompletionSource _yielded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource? _permit;
    private long _started;
    private double _milliseconds;
    private bool _disposed;

    internal Task Yielded => _yielded.Task;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cancellation.Cancel();
        _permit?.TrySetCanceled();
        _cancellation.Dispose();
    }

    internal void BeginSlice(double milliseconds)
    {
        _milliseconds = milliseconds;
        _started = Stopwatch.GetTimestamp();
        _yielded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource? permit = _permit;
        _permit = null;
        permit?.TrySetResult();
    }

    internal ValueTask CheckpointAsync()
    {
        _cancellation.Token.ThrowIfCancellationRequested();
        if (Stopwatch.GetElapsedTime(_started).TotalMilliseconds < _milliseconds)
        {
            return ValueTask.CompletedTask;
        }

        var permit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _permit = permit;
        _yielded.TrySetResult();
        return new(permit.Task);
    }
}
