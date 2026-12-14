namespace Lumyte.Pipelines.Execution;

/// <summary>Owns isolated state and executes borrowed bindings in bounded FIFO order.</summary>
public sealed class PipelineSession : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly PipelineStateStore _store;
    private readonly int _maxPending;
    private Task _tail = Task.CompletedTask;
    private int _pending;
    private bool _closed;

    /// <summary>Initializes a new instance of the <see cref="PipelineSession"/> class.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="options">The options.</param>
    public PipelineSession(PipelineStateLayout layout, PipelineSessionOptions options)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPendingRuns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxOwnedValues);
        _maxPending = options.MaxPendingRuns;
        _store = new(layout, options.MaxOwnedValues);
    }

    /// <summary>Reserves admission and executes one fresh binding instance.</summary>
    /// <param name="binding">The binding.</param>
    /// <param name="input">The input.</param>
    /// <param name="cancellationToken">The cancellationToken.</param>
    /// <returns>The operation result.</returns>
    /// <typeparam name="TInput">The ordinary input type.</typeparam>
    /// <typeparam name="TOutput">The selected output type.</typeparam>
    public ValueTask<TOutput> ExecuteAsync<TInput, TOutput>(CpuTemplateBinding<PipelineStateInput<TInput>, TOutput> binding, TInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(binding);
        (Task Before, TaskCompletionSource Done) reservation = Reserve();
        return RunAsync();
        async ValueTask<TOutput> RunAsync()
        {
            await reservation.Before.ConfigureAwait(false);
            PipelineStateContext? context = null;
            bool committed = false;
            bool canceled = false;
            using CancellationTokenRegistration registration = cancellationToken.Register(() =>
            {
                lock (_gate)
                {
                    if (!committed)
                    {
                        canceled = true;
                    }
                }
            });
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                context = new(_store);
                TOutput output;
                using (CompiledCpuPipeline<PipelineStateInput<TInput>, TOutput> instance = binding.CreateInstance())
                {
                    output = await instance.ExecuteAsync(new(input, context), cancellationToken).ConfigureAwait(false);
                }

                lock (_gate)
                {
                    if (canceled)
                    {
                        throw new OperationCanceledException(cancellationToken);
                    }

                    _store.Finish(context, true);
                    committed = true;
                }

                return output;
            }
            finally
            {
                try
                {
                    if (context is not null && !committed)
                    {
                        _store.Finish(context, false);
                    }

                    await _store.ReleaseAsync().ConfigureAwait(false);
                }
                finally
                {
                    Complete(reservation.Done);
                }
            }
        }
    }

    /// <summary>Restores borrowed initial values after preceding executions.</summary>
    /// <param name="cancellationToken">The cancellationToken.</param>
    /// <returns>The operation result.</returns>
    public ValueTask ResetAsync(CancellationToken cancellationToken = default)
    {
        (Task Before, TaskCompletionSource Done) reservation = Reserve();
        return ResetCoreAsync();
        async ValueTask ResetCoreAsync()
        {
            await reservation.Before.ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                _store.Reset();
                await _store.ReleaseAsync().ConfigureAwait(false);
            }
            finally
            {
                Complete(reservation.Done);
            }
        }
    }

    /// <summary>Closes admission, drains execution and retries only unreleased ownership.</summary>
    /// <returns>The operation result.</returns>
    public ValueTask DisposeAsync()
    {
        Task before;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            _closed = true;
            before = _tail;
            _tail = done.Task;
        }

        return DisposeCoreAsync();
        async ValueTask DisposeCoreAsync()
        {
            await before.ConfigureAwait(false);
            try
            {
                _store.Reset();
                await _store.ReleaseAsync().ConfigureAwait(false);
            }
            finally
            {
                done.SetResult();
            }
        }
    }

    private (Task Before, TaskCompletionSource Done) Reserve()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            if (_pending == _maxPending)
            {
                throw new InvalidOperationException("Session admission capacity exhausted.");
            }

            _pending++;
            Task before = _tail;
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _tail = done.Task;
            return (before, done);
        }
    }

    private void Complete(TaskCompletionSource done)
    {
        lock (_gate)
        {
            _pending--;
            done.SetResult();
        }
    }
}
