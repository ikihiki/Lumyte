using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Keeps owned native execution handles reachable until completion and retryable cleanup.</summary>
internal sealed class GraphicsOwnedExecution(IGraphicDevice device) : IDisposable
{
    private IGraphicsCommandBuffer? _commands;
    private IGraphicsSubmission? _submission;

    public void Dispose()
    {
        if (_submission is { Status: SubmissionStatus.Pending } || _commands is { State: CommandBufferState.Submitted })
        {
            throw new InvalidOperationException("GPU completion is uncertain; retry asynchronous retirement before releasing resources.");
        }

        _submission?.Dispose();
        _submission = null;
        _commands?.Dispose();
        _commands = null;
    }

    internal async ValueTask ExecuteAsync(Func<IGraphicsCommandBuffer, ValueTask> record, Action<IGraphicsCommandBuffer>? completed, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        _commands = device.CreateCommandBuffer(new());
        Exception? failure = null;
        try
        {
            await record(_commands).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            _commands.Finish();
            token.ThrowIfCancellationRequested();
            _submission = device.Queue.Submit([_commands]);

            // Cancellation cancels the caller's operation, never ownership of submitted GPU work.
            await _submission.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            if (_submission.Status != SubmissionStatus.Completed || _commands.State != CommandBufferState.Completed)
            {
                throw new InvalidOperationException("Graphics execution did not complete successfully.");
            }

            completed?.Invoke(_commands);
        }
        catch (Exception error)
        {
            failure = error;
            throw;
        }
        finally
        {
            if (failure is null)
            {
                Dispose();
            }
            else
            {
                try
                {
                    Dispose();
                }
                catch (Exception cleanup)
                {
                    // Preserve the execution failure and keep failed cleanup handles reachable for retry.
                    failure.Data["Lumyte.Graphics.ExecutionCleanup"] = cleanup;
                }
            }
        }

        token.ThrowIfCancellationRequested();
    }

    internal async ValueTask DrainAsync()
    {
        if (_submission is { Status: SubmissionStatus.Pending })
        {
            await _submission.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        }

        Dispose();
    }
}
