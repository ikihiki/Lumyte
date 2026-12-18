namespace Lumyte.Diagnostics.UI.Automation.Client;

/// <summary>Samples one remote page sequentially and encodes only on the operator machine.</summary>
public sealed class UiVideoRecording : IAsyncDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly CancellationTokenSource _abort;
    private readonly Task<UiVideoRecordingResult> _completion;
    private readonly TimeProvider _clock;
    private readonly long _origin;
    private readonly object _gate = new();
    private readonly VideoAnnotationSession? _annotations;
    private long _stopTicks = long.MaxValue;
    private Task? _disposal;
    private int _stepActive;

    private UiVideoRecording(Func<CancellationToken, Task<byte[]>> capture, IUiVideoEncoder encoder, UiVideoRecordingOptions options, string path, byte[] first, CancellationToken cancellationToken, VideoAnnotationSession? annotations, TimeProvider clock)
    {
        _clock = clock;
        _origin = clock.GetTimestamp();
        _annotations = annotations;
        _abort = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _completion = Task.Run(() => RunAsync(capture, encoder, options, path, first));
    }

    /// <summary>Gets completion, including automatic duration stop and background capture/encoder failures.</summary>
    public Task<UiVideoRecordingResult> Completion => _completion;

    /// <summary>Displays one public step label while invoking its body exactly once, without inserting waits or retries.</summary>
    /// <param name="label">Public video text, at most 128 printable characters.</param>
    /// <param name="action">The operation sequence, invoked once.</param>
    /// <param name="cancellationToken">Cancels the step body, not the recording lifetime.</param>
    /// <returns>The unchanged body outcome; nested or parallel steps are rejected.</returns>
    public async Task StepAsync(string label, Func<CancellationToken, Task> action, CancellationToken cancellationToken = default)
    {
        VideoAnnotationSession.ValidateLabel(label);
        ArgumentNullException.ThrowIfNull(action);
        cancellationToken.ThrowIfCancellationRequested();
        if (_completion.IsCompleted || Interlocked.CompareExchange(ref _stepActive, 1, 0) != 0)
        {
            throw new InvalidOperationException("The recording ended or already has an active step.");
        }

        try
        {
            _annotations?.SetStep(label);
            await action(cancellationToken);
        }
        finally
        {
            _annotations?.SetStep(null);
            Interlocked.Exchange(ref _stepActive, 0);
        }
    }

    /// <summary>Annotates an already dispatched pointer observation; never injects input or guesses positions.</summary>
    /// <param name="target">Actual observed target geometry, matched against each recorded frame.</param>
    /// <param name="position">Actual surface-local logical position.</param>
    /// <param name="phase">The observed transition of one pointer stream.</param>
    /// <remarks>Call in dispatch order on receipt. Receipt time is used, never backdated. Enable PointerTrail explicitly.</remarks>
    public void AnnotatePointer(Lumyte.Diagnostics.UI.Automation.Contracts.UiRemoteExecutionTarget target, Lumyte.Diagnostics.UI.Automation.Contracts.UiRemotePoint position, UiVideoPointerPhase phase)
    {
        if (_completion.IsCompleted || Volatile.Read(ref _stopTicks) != long.MaxValue)
        {
            throw new InvalidOperationException("The recording has ended.");
        }

        if (_annotations is null)
        {
            throw new InvalidOperationException("Enable video annotations before reporting pointer observations.");
        }

        _annotations.ObservePointer(target, position, phase);
    }

    /// <summary>Stops sampling and publishes the finalized file. Canceling the wait does not abort finalization.</summary>
    /// <param name="cancellationToken">Cancels only this wait; dispose to abort the recording.</param>
    /// <returns>The same result on repeated calls.</returns>
    public Task<UiVideoRecordingResult> StopAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (_disposal is null)
            {
                Interlocked.CompareExchange(ref _stopTicks, _clock.GetElapsedTime(_origin).Ticks, long.MaxValue);
                _stop.Cancel();
            }
        }

        return _completion.WaitAsync(cancellationToken);
    }

    /// <summary>Aborts unfinished recording, reaps FFmpeg and removes temporary output without publishing.</summary>
    /// <returns>Cleanup completion. Non-cancellation recording failures remain observable through Completion.</returns>
    public ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            return new(_disposal ??= DisposeCoreAsync());
        }
    }

    internal static async Task<UiVideoRecording> StartAsync(Func<CancellationToken, Task<byte[]>> capture, IUiVideoEncoder encoder, UiVideoRecordingOptions options, string path, CancellationToken cancellationToken, VideoAnnotationSession? annotations = null, TimeProvider? clock = null)
    {
        try
        {
            byte[] first = await capture(cancellationToken);
            await encoder.WriteAsync(first, cancellationToken);
            return new(capture, encoder, options, path, first, cancellationToken, annotations, clock ?? TimeProvider.System);
        }
        catch
        {
            await encoder.DisposeAsync();
            throw;
        }
    }

    internal static long FrameCount(TimeSpan elapsed, int fps) => Math.Max(1, (long)Math.Ceiling(elapsed.TotalSeconds * fps));

    private async Task DisposeCoreAsync()
    {
        await _abort.CancelAsync();
        try
        {
            await _completion;
        }
        catch
        {
            // StopAsync and Completion retain failures without masking an original UI operation error.
        }
        finally
        {
            _abort.Dispose();
            _stop.Dispose();
        }
    }

    private async Task<UiVideoRecordingResult> RunAsync(Func<CancellationToken, Task<byte[]>> capture, IUiVideoEncoder encoder, UiVideoRecordingOptions options, string path, byte[] first)
    {
        using var duration = new CancellationTokenSource(options.MaximumDuration);
        using var sampling = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token, _abort.Token, duration.Token);
        byte[] previous = first;
        long captured = 1;
        long encoded = 1;
        try
        {
            while (true)
            {
                byte[] next;
                try
                {
                    await Task.Delay(options.SampleInterval, sampling.Token);
                    next = await capture(sampling.Token);
                    sampling.Token.ThrowIfCancellationRequested();
                }
                catch (OperationCanceledException) when (sampling.IsCancellationRequested && !_abort.IsCancellationRequested)
                {
                    // Only observation cancellation is graceful; encoder timeouts must still fail.
                    break;
                }

                TimeSpan elapsed = _clock.GetElapsedTime(_origin);
                await FillAsync(elapsed, _abort.Token);

                // Keep the newest sample for the next elapsed timeline slot. Sampling
                // faster than the output frame rate must not advance encoded time.
                previous = next;
                captured++;
            }

            _abort.Token.ThrowIfCancellationRequested();
            using var finalization = CancellationTokenSource.CreateLinkedTokenSource(_abort.Token);
            finalization.CancelAfter(options.EncoderTimeout);
            long ticks = Math.Min(_clock.GetElapsedTime(_origin).Ticks, Interlocked.Read(ref _stopTicks));
            await FillAsync(TimeSpan.FromTicks(ticks), finalization.Token);
            if (_stop.IsCancellationRequested && !duration.IsCancellationRequested)
            {
                byte[] final = await capture(finalization.Token);
                await encoder.WriteAsync(final, finalization.Token);
                captured++;
                encoded++;
            }

            await encoder.CompleteAsync(finalization.Token);
            return new(path, captured, encoded, TimeSpan.FromSeconds((double)encoded / options.FramesPerSecond));
        }
        finally
        {
            try
            {
                await encoder.DisposeAsync();
            }
            finally
            {
                _annotations?.Dispose();
            }
        }

        async Task FillAsync(TimeSpan elapsed, CancellationToken token)
        {
            TimeSpan bounded = elapsed < options.MaximumDuration ? elapsed : options.MaximumDuration;
            long count = FrameCount(bounded, options.FramesPerSecond);
            while (encoded < count)
            {
                await encoder.WriteAsync(previous, token);
                encoded++;
            }
        }
    }
}
