using Lumyte.Diagnostics.UI.Automation.Client;
using Lumyte.UI.Automation.Tests;
using Xunit;

namespace Lumyte.Diagnostics.UI.Automation.Tests;

/// <summary>Checks client-side recording lifecycle independently of FFmpeg installation and game rendering.</summary>
public sealed class VideoRecordingTests
{
    /// <summary>Checks slow captures preserve elapsed time instead of accelerating playback.</summary>
    /// <param name="milliseconds">Elapsed capture time.</param>
    /// <param name="fps">Output frame rate.</param>
    /// <param name="expected">Expected output frames.</param>
    [Theory]
    [InlineData(0, 30, 1)]
    [InlineData(100, 30, 3)]
    [InlineData(250, 30, 8)]
    [InlineData(1100, 30, 33)]
    public void FrameTimingRoundsUp(int milliseconds, int fps, long expected) => Assert.Equal(expected, UiVideoRecording.FrameCount(TimeSpan.FromMilliseconds(milliseconds), fps));

    /// <summary>Checks fast samples replace pending images without advancing the encoded timeline.</summary>
    /// <returns>The asynchronous check.</returns>
    [Fact]
    public async Task FastSamplesRetainLatestImageUntilNextTimelineSlotAsync()
    {
        var clock = new ManualClock();
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var encoder = new Encoder();
        int captures = 0;
        async Task<byte[]> CaptureAsync(CancellationToken token)
        {
            int number = ++captures;
            if (number == 8)
            {
                pending.SetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }
            else if (number is > 1 and < 8)
            {
                clock.Advance(TimeSpan.FromMilliseconds(number == 7 ? 750 : number == 5 ? 500 : 250));
            }

            return [(byte)number];
        }

        var options = new UiVideoRecordingOptions { FramesPerSecond = 1, SampleInterval = TimeSpan.FromMilliseconds(100) };
        await using UiVideoRecording recording = await UiVideoRecording.StartAsync(CaptureAsync, encoder, options, "demo.webm", default, clock: clock);
        await pending.Task.WaitAsync(TimeSpan.FromSeconds(5));
        UiVideoRecordingResult result = await recording.StopAsync();
        Assert.Equal(new byte[] { 1, 4, 6, 9 }, encoder.Images);
        Assert.Equal(4, result.EncodedFrames);
        Assert.Equal(8, result.CapturedFrames);
        Assert.Equal(TimeSpan.FromSeconds(4), result.Duration);
    }

    /// <summary>Checks automatic expiry cannot exhaust a low-FPS budget once per capture.</summary>
    /// <returns>The asynchronous check.</returns>
    [Fact]
    public async Task FastSamplesStayWithinAutomaticDurationBudgetAsync()
    {
        var encoder = new Encoder();
        var options = new UiVideoRecordingOptions { FramesPerSecond = 1, SampleInterval = TimeSpan.FromMilliseconds(100), MaximumDuration = TimeSpan.FromMilliseconds(450) };
        await using UiVideoRecording recording = await UiVideoRecording.StartAsync(_ => Task.FromResult<byte[]>([1]), encoder, options, "demo.webm", default);
        UiVideoRecordingResult result = await recording.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(result.CapturedFrames > 1);
        Assert.Equal(1, result.EncodedFrames);
    }

    /// <summary>Checks bounded options reject invalid rates, sizes, deadlines and budgets.</summary>
    [Fact]
    public void SettingsAreBounded()
    {
        new UiVideoRecordingOptions().Validate();
        UiVideoRecordingOptions[] invalid =
        [
            new() { FramesPerSecond = 0 }, new() { FramesPerSecond = 61 },
            new() { Width = 1279 }, new() { Height = 0 },
            new() { MaximumDuration = TimeSpan.Zero }, new() { MaximumDuration = TimeSpan.FromMinutes(11) },
            new() { SampleInterval = TimeSpan.Zero }, new() { MaximumOutputBytes = 0 },
            new() { EncoderTimeout = TimeSpan.FromMilliseconds(1) },
        ];
        foreach (UiVideoRecordingOptions options in invalid)
        {
            Assert.Throws<ArgumentOutOfRangeException>(options.Validate);
        }
    }

    /// <summary>Checks startup waits for capture and submits a first frame before returning.</summary>
    /// <returns>The asynchronous check.</returns>
    [Fact]
    public async Task StartupAndRepeatedStopAsync()
    {
        var first = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var encoder = new Encoder();
        Task<UiVideoRecording> starting = UiVideoRecording.StartAsync(_ => first.Task, encoder, new(), "demo.webm", default);
        Assert.False(starting.IsCompleted);
        Assert.Equal(0, encoder.Frames);
        first.SetResult([1]);
        await using UiVideoRecording recording = await starting.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, encoder.Frames);
        UiVideoRecordingResult result = await recording.StopAsync();
        Assert.Same(result, await recording.StopAsync());
        Assert.Equal(1, encoder.Completions);
        Assert.Equal(1, encoder.Disposals);
        Assert.Equal(2, result.CapturedFrames);
        Assert.Equal(encoder.Frames, result.EncodedFrames);
    }

    /// <summary>Checks cancellation during startup releases an already-started encoder.</summary>
    /// <returns>The asynchronous check.</returns>
    [Fact]
    public async Task StartupFailureCleansEncoderAsync()
    {
        var encoder = new Encoder();
        await Assert.ThrowsAsync<IOException>(() => UiVideoRecording.StartAsync(_ => Task.FromException<byte[]>(new IOException("capture failed")), encoder, new(), "demo.webm", default));
        Assert.Equal(1, encoder.Disposals);
        Assert.Equal(0, encoder.Completions);
    }

    /// <summary>Checks disposal aborts instead of silently publishing an incomplete demonstration.</summary>
    /// <returns>The asynchronous check.</returns>
    [Fact]
    public async Task DisposeAbortsWithoutPublishingAsync()
    {
        var encoder = new Encoder();
        UiVideoRecording recording = await UiVideoRecording.StartAsync(_ => Task.FromResult<byte[]>([1]), encoder, new(), "demo.webm", default);
        await Task.WhenAll(recording.DisposeAsync().AsTask(), recording.DisposeAsync().AsTask());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recording.Completion);
        Assert.Equal(0, encoder.Completions);
        Assert.Equal(1, encoder.Disposals);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recording.StopAsync());
    }

    /// <summary>Checks the startup token remains an abort token throughout the session.</summary>
    /// <returns>The asynchronous check.</returns>
    [Fact]
    public async Task LifetimeCancellationAbortsAsync()
    {
        using var cancel = new CancellationTokenSource();
        var encoder = new Encoder();
        await using UiVideoRecording recording = await UiVideoRecording.StartAsync(_ => Task.FromResult<byte[]>([1]), encoder, new(), "demo.webm", cancel.Token);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recording.Completion.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(0, encoder.Completions);
        Assert.Equal(1, encoder.Disposals);
    }

    /// <summary>Checks graceful stop cancels one in-flight capture without parallel requests or extra recording time.</summary>
    /// <returns>The asynchronous check.</returns>
    [Fact]
    public async Task StopCancelsInflightObservationAsync()
    {
        int captures = 0;
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var encoder = new Encoder();
        async Task<byte[]> CaptureAsync(CancellationToken token)
        {
            int number = Interlocked.Increment(ref captures);
            if (number != 2)
            {
                return [(byte)number];
            }

            pending.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return [2];
        }

        await using UiVideoRecording recording = await UiVideoRecording.StartAsync(CaptureAsync, encoder, new() { SampleInterval = TimeSpan.FromMilliseconds(100) }, "demo.webm", default);
        await pending.Task.WaitAsync(TimeSpan.FromSeconds(5));
        UiVideoRecordingResult result = await recording.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(3, captures);
        Assert.Equal(2, result.CapturedFrames);
        Assert.Equal(1, encoder.Completions);
        Assert.True(result.EncodedFrames > 1);
    }

    /// <summary>Checks duration expiry succeeds and output has a bounded frame count even with a stalled capture.</summary>
    /// <returns>The asynchronous check.</returns>
    [Fact]
    public async Task DurationExpiryFinalizesAsync()
    {
        int captures = 0;
        var encoder = new Encoder();
        async Task<byte[]> CaptureAsync(CancellationToken token)
        {
            if (Interlocked.Increment(ref captures) > 1)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }

            return [1];
        }

        var options = new UiVideoRecordingOptions { MaximumDuration = TimeSpan.FromMilliseconds(300), SampleInterval = TimeSpan.FromMilliseconds(100) };
        await using UiVideoRecording recording = await UiVideoRecording.StartAsync(CaptureAsync, encoder, options, "demo.webm", default);
        UiVideoRecordingResult result = await recording.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(9, result.EncodedFrames);
        Assert.Equal(1, encoder.Completions);
    }

    /// <summary>Checks failures are observable without publishing or leaking an encoder.</summary>
    /// <returns>The asynchronous check.</returns>
    [Fact]
    public async Task BackgroundCaptureFailureIsObservableAsync()
    {
        int captures = 0;
        var encoder = new Encoder();
        Task<byte[]> CaptureAsync(CancellationToken token) => Interlocked.Increment(ref captures) == 1 ? Task.FromResult<byte[]>([1]) : Task.FromException<byte[]>(new IOException("lost connection"));
        await using UiVideoRecording recording = await UiVideoRecording.StartAsync(CaptureAsync, encoder, new() { SampleInterval = TimeSpan.FromMilliseconds(100) }, "demo.webm", default);
        await Assert.ThrowsAsync<IOException>(() => recording.Completion.WaitAsync(TimeSpan.FromSeconds(5)));
        await Assert.ThrowsAsync<IOException>(() => recording.StopAsync());
        Assert.Equal(0, encoder.Completions);
        Assert.Equal(1, encoder.Disposals);
    }

    /// <summary>Checks a stop concurrent with an encoder timeout cannot turn that timeout into successful output.</summary>
    /// <returns>The asynchronous check.</returns>
    [Fact]
    public async Task EncoderTimeoutDuringStopStillFailsAsync()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var encoder = new Encoder
        {
            OnWrite = async (frame, token) =>
            {
                if (frame == 2)
                {
                    entered.TrySetResult();
                    await release.Task;
                    throw new OperationCanceledException("encoder write timeout");
                }
            },
        };
        await using UiVideoRecording recording = await UiVideoRecording.StartAsync(_ => Task.FromResult<byte[]>([1]), encoder, new() { SampleInterval = TimeSpan.FromMilliseconds(100) }, "demo.webm", default);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Task<UiVideoRecordingResult> stopped = recording.StopAsync();
        release.SetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stopped);
        Assert.Equal(0, encoder.Completions);
        Assert.Equal(1, encoder.Disposals);
    }

    /// <summary>Checks a step invokes its body once and preserves its exception without retrying.</summary>
    /// <returns>The asynchronous check.</returns>
    [Fact]
    public async Task StepBodyRunsOnceAndPreservesFailureAsync()
    {
        var encoder = new Encoder();
        await using UiVideoRecording recording = await UiVideoRecording.StartAsync(_ => Task.FromResult<byte[]>([1]), encoder, new(), "demo.webm", default);
        int calls = 0;
        await Assert.ThrowsAsync<IOException>(() => recording.StepAsync("保存", token =>
        {
            calls++;
            return Task.FromException(new IOException("original failure"));
        }));
        Assert.Equal(1, calls);
        await recording.StepAsync("確認", token =>
        {
            calls++;
            return Task.CompletedTask;
        });
        Assert.Equal(2, calls);
        await recording.StopAsync();
    }

    /// <summary>Checks nested steps are rejected before the nested body runs.</summary>
    /// <returns>The asynchronous check.</returns>
    [Fact]
    public async Task NestedStepCannotRunAnExtraBodyAsync()
    {
        var encoder = new Encoder();
        await using UiVideoRecording recording = await UiVideoRecording.StartAsync(_ => Task.FromResult<byte[]>([1]), encoder, new(), "demo.webm", default);
        int nested = 0;
        Task InnerAsync(CancellationToken token)
        {
            nested++;
            return Task.CompletedTask;
        }

        Task OuterAsync(CancellationToken token) => recording.StepAsync("内側", InnerAsync, token);
        await Assert.ThrowsAsync<InvalidOperationException>(() => recording.StepAsync("外側", OuterAsync));
        Assert.Equal(0, nested);
        await recording.StopAsync();
    }

    private sealed class Encoder : IUiVideoEncoder
    {
        internal Func<int, CancellationToken, ValueTask>? OnWrite { get; init; }

        internal List<byte> Images { get; } = [];

        internal int Frames { get; private set; }

        internal int Completions { get; private set; }

        internal int Disposals { get; private set; }

        public ValueTask WriteAsync(ReadOnlyMemory<byte> png, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Images.Add(png.Span[0]);
            Frames++;
            return OnWrite?.Invoke(Frames, cancellationToken) ?? ValueTask.CompletedTask;
        }

        public Task CompleteAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Completions++;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            Disposals++;
            return ValueTask.CompletedTask;
        }
    }
}
