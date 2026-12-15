using System.Collections.Concurrent;

namespace Lumyte.UI.Tests;

/// <summary>Checks asynchronous conversion uses the surface's ordinary owner delivery boundary.</summary>
public sealed partial class AsyncSignalTests
{
    private sealed class Dispatcher : IUiDispatcher
    {
        private readonly ConcurrentQueue<Action> _pending = new();

        public bool CheckAccess() => true;

        public ValueTask InvokeAsync(Action action, CancellationToken cancellationToken = default)
        {
            return new(InvokeAsync(
                () =>
                {
                    action();
                    return true;
                },
                cancellationToken).AsTask());
        }

        public ValueTask<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken = default)
        {
            var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending.Enqueue(() =>
            {
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    completion.SetResult(action());
                }
                catch (Exception error)
                {
                    completion.SetException(error);
                }
            });
            return new(completion.Task);
        }

        internal void Drain()
        {
            while (_pending.TryDequeue(out Action? action))
            {
                action();
            }
        }
    }
}
