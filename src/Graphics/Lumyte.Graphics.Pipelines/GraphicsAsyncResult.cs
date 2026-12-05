namespace Lumyte.Graphics.Pipelines;

internal static class GraphicsAsyncResult
{
    internal static ValueTask<TResult> Map<T, TResult>(ValueTask<T> operation, Func<T, TResult> map, Action close)
    {
        Task<T> work = operation.AsTask();
        var completion = new TaskCompletionSource<TResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = Complete();
        return new(completion.Task);

        async Task Complete()
        {
            try
            {
                T value = await work.ConfigureAwait(false);
                TResult result = map(value);
                close();
                completion.TrySetResult(result);
            }
            catch (Exception error)
            {
                close();
                if (work.IsCanceled && error is OperationCanceledException canceled)
                {
                    completion.TrySetCanceled(canceled.CancellationToken);
                }
                else
                {
                    completion.TrySetException(error);
                }
            }
        }
    }
}
