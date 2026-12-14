namespace Lumyte.Graphics.Pipelines;

// Preserve the source's fault/cancel distinction, including deliberately faulted cancellation exceptions.
// Task conversion observes source-backed ValueTasks exactly once; no worker or scheduler is created.
internal static class GraphicsPreparationOperation
{
    internal static ValueTask<TResult> Map<T, TResult>(ValueTask<T> operation, Func<T, TResult> result)
    {
        Task<T> task = operation.AsTask();
        var completion = new TaskCompletionSource<TResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = CompleteAsync();
        return new(completion.Task);

        async Task CompleteAsync()
        {
            try
            {
                T value = await task.ConfigureAwait(false);
                completion.TrySetResult(result(value));
            }
            catch (Exception error)
            {
                if (task.IsCanceled)
                {
                    completion.TrySetCanceled(error is OperationCanceledException canceled ? canceled.CancellationToken : new CancellationToken(true));
                }
                else
                {
                    completion.TrySetException(error);
                }
            }
        }
    }

    internal static ValueTask<T> Map<T>(ValueTask operation, Func<T> result, Action cleanup)
    {
        Task task = operation.AsTask();
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = CompleteAsync();
        return new(completion.Task);

        async Task CompleteAsync()
        {
            Exception? failure = null;
            T value = default!;
            bool cleanupFailed = false;
            try
            {
                await task.ConfigureAwait(false);
                value = result();
            }
            catch (Exception error)
            {
                failure = error;
            }
            finally
            {
                try
                {
                    cleanup();
                }
                catch (Exception error)
                {
                    cleanupFailed = true;
                    if (failure is null || task.IsCanceled)
                    {
                        failure = error;
                    }
                }
            }

            if (failure is null)
            {
                completion.TrySetResult(value);
            }
            else if (task.IsCanceled && !cleanupFailed)
            {
                completion.TrySetCanceled(failure is OperationCanceledException canceled ? canceled.CancellationToken : new CancellationToken(true));
            }
            else
            {
                completion.TrySetException(failure);
            }
        }
    }
}
