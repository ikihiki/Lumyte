using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Keeps owned native execution handles reachable until completion and retryable cleanup.</summary>
internal sealed class GraphicsOwnedExecution(IGraphicDevice device, string commandLabel, GraphicsSubmissionAttempt? attempt = null) : IDisposable
{
    private IGraphicsCommandBuffer? _commands;
    private IGraphicsSubmission? _submission;

    internal bool GpuCompleted { get; private set; }

    internal IGraphicsCommandBuffer Commands => _commands ?? throw new InvalidOperationException("Commands have not been created.");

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

    internal void Create() => _commands = device.CreateCommandBuffer(new() { Label = commandLabel });

    internal void Finish() => Commands.Finish();

    internal void Submit()
    {
        IGraphicsQueue queue = device.Queue;
        IReadOnlyList<IGraphicsCommandBuffer> buffers = [Commands];

        // A failing queue may already have issued native work before creating a receipt.
        attempt?.EnterQueue();
        _submission = queue.Submit(buffers);
        attempt?.Submitted.TrySetResult();
    }

    internal async ValueTask WaitAsync()
    {
        if (_submission is null)
        {
            return;
        }

        await _submission.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        if (_submission.Status != SubmissionStatus.Completed || Commands.State != CommandBufferState.Completed)
        {
            throw new InvalidOperationException("Graphics execution did not complete successfully.");
        }

        GpuCompleted = true;
    }

    internal async ValueTask ExecuteAsync(Func<ValueTask> run, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Exception? failure = null;
        try
        {
            await run().ConfigureAwait(false);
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
