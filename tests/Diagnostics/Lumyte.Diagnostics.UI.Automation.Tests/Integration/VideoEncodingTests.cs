using System.Diagnostics;
using Lumyte.Diagnostics.UI.Automation.Client;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Xunit;

namespace Lumyte.Diagnostics.UI.Automation.Tests;

/// <summary>Checks real optional FFmpeg output and cleanup; set LUMYTE_TEST_FFMPEG to enable.</summary>
public sealed class VideoEncodingTests
{
    private static readonly byte[] _red = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAIAAAD91JpzAAAAEElEQVR4nGP4z8AARAwQCgAf7gP9i18U1AAAAABJRU5ErkJggg==");
    private static readonly byte[] _blue = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAIAAAD91JpzAAAAD0lEQVR4nGNgYPgPRmAKABf2A/1+6zfzAAAAAElFTkSuQmCC");

    /// <summary>Checks a real WebM decodes with the expected dimensions, first/last colors and frame count.</summary>
    /// <returns>The asynchronous check.</returns>
    [FfmpegFact]
    [Trait("Execution", "Integration")]
    public async Task RealVideoDecodesAndIncludesFinalStateAsync()
    {
        using var directory = new TemporaryDirectory();
        string output = Path.Combine(directory.Path, "video with spaces.webm");
        UiVideoRecordingOptions options = Options();
        var encoder = new FfmpegUiVideoEncoder(output, options);
        bool changed = false;
        Task<byte[]> CaptureAsync(CancellationToken token) => Task.FromResult(Volatile.Read(ref changed) ? _blue : _red);
        await using UiVideoRecording recording = await UiVideoRecording.StartAsync(CaptureAsync, encoder, options, output, default);
        Assert.False(File.Exists(output));
        await Task.Delay(250);
        Volatile.Write(ref changed, true);
        UiVideoRecordingResult result = await recording.StopAsync();
        Assert.True(File.Exists(output));
        byte[] frames = await DecodeAsync(output);
        const int FrameSize = 16 * 16 * 3;
        Assert.Equal(result.EncodedFrames * FrameSize, frames.LongLength);
        Assert.True(frames[0] > 220 && frames[1] < 30 && frames[2] < 30);
        Assert.True(frames[^3] < 30 && frames[^2] < 30 && frames[^1] > 220);
        Assert.Empty(Directory.GetDirectories(directory.Path));
    }

    /// <summary>Checks the public page API records while ordinary authenticated input continues.</summary>
    /// <returns>The asynchronous check.</returns>
    [FfmpegFact]
    [Trait("Execution", "Integration")]
    public async Task PublicRecordingUsesExistingScreenshotWireAndDoesNotReplayInputAsync()
    {
        using var directory = new TemporaryDirectory();
        using var handler = new LoopbackHandler(image: _red);
        using var http = new HttpClient(handler) { BaseAddress = new("http://diagnostics/") };
        await using var client = new UiAutomationDiagnosticsClient(http, await handler.Ready);
        UiRemoteTarget target = Assert.Single(await client.ListTargetsAsync());
        await using UiRemoteControl control = await client.AcquireControlAsync(target.Id);
        string output = Path.Combine(directory.Path, "wire.webm");
        await using UiVideoRecording recording = await client.Page(target.Id).StartRecordingAsync(output, Options());
        await control.Page.GetByTestId("save").ClickAsync();
        await control.Page.Expect(control.Page.GetByTestId("saved-indicator")).ToBeVisibleAsync();
        UiVideoRecordingResult result = await recording.StopAsync();
        Assert.Equal(1, handler.Clicks);
        Assert.True(result.CapturedFrames >= 2);
        Assert.NotEmpty(await DecodeAsync(output));
        Assert.Empty(Directory.GetDirectories(directory.Path));
    }

    /// <summary>Checks abort kills and reaps the process, leaving neither final nor partial output.</summary>
    /// <returns>The asynchronous check.</returns>
    [FfmpegFact]
    [Trait("Execution", "Integration")]
    public async Task AbortRemovesUnpublishedOutputAsync()
    {
        using var directory = new TemporaryDirectory();
        string output = Path.Combine(directory.Path, "aborted.webm");
        UiVideoRecordingOptions options = Options();
        UiVideoRecording recording = await UiVideoRecording.StartAsync(_ => Task.FromResult(_red), new FfmpegUiVideoEncoder(output, options), options, output, default);
        await recording.DisposeAsync();
        Assert.Empty(Directory.GetFileSystemEntries(directory.Path));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recording.Completion);
    }

    /// <summary>Checks a full destination is never overwritten, including a destination created during encoding.</summary>
    /// <returns>The asynchronous check.</returns>
    [FfmpegFact]
    [Trait("Execution", "Integration")]
    public async Task DestinationRaceDoesNotOverwriteAsync()
    {
        using var directory = new TemporaryDirectory();
        string output = Path.Combine(directory.Path, "existing.webm");
        UiVideoRecordingOptions options = Options();
        await using UiVideoRecording recording = await UiVideoRecording.StartAsync(_ => Task.FromResult(_red), new FfmpegUiVideoEncoder(output, options), options, output, default);
        await File.WriteAllTextAsync(output, "preserved");
        await Assert.ThrowsAnyAsync<IOException>(() => recording.StopAsync());
        Assert.Equal("preserved", await File.ReadAllTextAsync(output));
        Assert.Empty(Directory.GetDirectories(directory.Path));
    }

    /// <summary>Checks a failed initial PNG never publishes a video and its encoder is reaped.</summary>
    /// <returns>The asynchronous check.</returns>
    [FfmpegFact]
    [Trait("Execution", "Integration")]
    public async Task InvalidPngCleansStartedProcessAsync()
    {
        using var directory = new TemporaryDirectory();
        string output = Path.Combine(directory.Path, "invalid.webm");
        UiVideoRecordingOptions options = Options();
        await Assert.ThrowsAsync<InvalidDataException>(() => UiVideoRecording.StartAsync(_ => Task.FromResult<byte[]>([1, 2, 3]), new FfmpegUiVideoEncoder(output, options), options, output, default));
        Assert.Empty(Directory.GetFileSystemEntries(directory.Path));
    }

    /// <summary>Checks failed capture permission does not leave an encoder or output behind.</summary>
    /// <returns>The asynchronous check.</returns>
    [FfmpegFact]
    [Trait("Execution", "Integration")]
    public async Task WireHashFailureDoesNotPublishAsync()
    {
        using var directory = new TemporaryDirectory();
        using var handler = new LoopbackHandler(image: _red) { CorruptHash = true };
        using var http = new HttpClient(handler) { BaseAddress = new("http://diagnostics/") };
        await using var client = new UiAutomationDiagnosticsClient(http, await handler.Ready);
        UiRemoteTarget target = Assert.Single(await client.ListTargetsAsync());
        string output = Path.Combine(directory.Path, "bad-hash.webm");
        await Assert.ThrowsAsync<UiRemoteAutomationException>(() => client.Page(target.Id).StartRecordingAsync(output, Options()));
        Assert.Empty(Directory.GetFileSystemEntries(directory.Path));
        Assert.Empty(handler.ActionBodies);
    }

    /// <summary>Checks absent executables fail before any frame request and clean temporary output.</summary>
    [Fact]
    public void MissingExecutableAndInvalidDestinationsLeaveNoOutput()
    {
        using var directory = new TemporaryDirectory();
        string output = Path.Combine(directory.Path, "new.webm");
        Assert.ThrowsAny<Exception>(() => new FfmpegUiVideoEncoder(output, Options() with { FfmpegPath = Path.Combine(directory.Path, "missing-ffmpeg") }));
        Assert.Empty(Directory.GetFileSystemEntries(directory.Path));
        Assert.Throws<ArgumentException>(() => new FfmpegUiVideoEncoder(Path.Combine(directory.Path, "video.mp4"), Options()));
        File.WriteAllText(output, "existing");
        Assert.Throws<IOException>(() => new FfmpegUiVideoEncoder(output, Options()));
        Assert.Equal("existing", File.ReadAllText(output));
    }

    /// <summary>Checks the byte budget is enforced before publication, including encoder-buffered output.</summary>
    /// <returns>The asynchronous check.</returns>
    [FfmpegFact]
    [Trait("Execution", "Integration")]
    public async Task OutputBudgetFailureDoesNotPublishAsync()
    {
        using var directory = new TemporaryDirectory();
        string output = Path.Combine(directory.Path, "too-large.webm");
        UiVideoRecordingOptions options = Options() with { MaximumOutputBytes = 1 };
        await Assert.ThrowsAnyAsync<IOException>(async () =>
        {
            await using UiVideoRecording recording = await UiVideoRecording.StartAsync(_ => Task.FromResult(_red), new FfmpegUiVideoEncoder(output, options), options, output, default);
            await recording.StopAsync();
        });
        Assert.Empty(Directory.GetFileSystemEntries(directory.Path));
    }

    /// <summary>Checks a codec error is surfaced and a truncated PNG cannot publish an empty video.</summary>
    /// <returns>The asynchronous check.</returns>
    [FfmpegFact]
    [Trait("Execution", "Integration")]
    public async Task EncoderFailureDoesNotPublishAsync()
    {
        using var directory = new TemporaryDirectory();
        string output = Path.Combine(directory.Path, "corrupt.webm");
        UiVideoRecordingOptions options = Options();
        await Assert.ThrowsAnyAsync<IOException>(async () =>
        {
            await using UiVideoRecording recording = await UiVideoRecording.StartAsync(_ => Task.FromResult<byte[]>([137, 80, 78, 71, 13, 10, 26, 10]), new FfmpegUiVideoEncoder(output, options), options, output, default);
            await recording.StopAsync();
        });
        Assert.Empty(Directory.GetFileSystemEntries(directory.Path));
    }

    /// <summary>Checks FFmpeg cannot silently skip a corrupted final image after encoding valid frames.</summary>
    /// <returns>The asynchronous check.</returns>
    [FfmpegFact]
    [Trait("Execution", "Integration")]
    public async Task CorruptFinalFrameCannotBeSilentlySkippedAsync()
    {
        using var directory = new TemporaryDirectory();
        string output = Path.Combine(directory.Path, "corrupt-final.webm");
        UiVideoRecordingOptions options = Options();
        int requests = 0;
        Task<byte[]> CaptureAsync(CancellationToken token) => Task.FromResult(Interlocked.Increment(ref requests) == 1 ? _red : new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        await using UiVideoRecording recording = await UiVideoRecording.StartAsync(CaptureAsync, new FfmpegUiVideoEncoder(output, options), options, output, default);
        await Assert.ThrowsAnyAsync<IOException>(() => recording.StopAsync());
        Assert.Empty(Directory.GetFileSystemEntries(directory.Path));
    }

    /// <summary>Checks automatic operation labels are local-only and actual execution results survive real subtitle rendering.</summary>
    /// <returns>The asynchronous check.</returns>
    [FfmpegFact]
    [Trait("Execution", "Integration")]
    public async Task AnnotatedWireVideoRendersJapaneseCaptionsAsync()
    {
        using var directory = new TemporaryDirectory();
        using var handler = new LoopbackHandler(image: _red);
        using var http = new HttpClient(handler) { BaseAddress = new("http://diagnostics/") };
        await using var client = new UiAutomationDiagnosticsClient(http, await handler.Ready);
        UiRemoteTarget target = Assert.Single(await client.ListTargetsAsync());
        await using UiRemoteControl control = await client.AcquireControlAsync(target.Id);
        string output = Path.Combine(directory.Path, "annotations.webm");
        UiVideoRecordingOptions options = Options() with { Width = 640, Height = 360, Annotations = new() };
        await using UiVideoRecording recording = await client.Page(target.Id).StartRecordingAsync(output, options);
        await recording.StepAsync("保存処理", async token =>
        {
            await control.Page.GetByTestId("save").WithVideoLabel("公開ラベル").ClickAsync(cancellationToken: token);
            await Task.Delay(400, token);
        });
        await recording.StopAsync();
        Assert.Equal(1, handler.Clicks);
        Assert.DoesNotContain("公開ラベル", string.Join("\n", handler.ActionBodies));
        Assert.NotEmpty(handler.ExecutionTimeouts);
        Assert.All(handler.ExecutionTimeouts, timeout => Assert.InRange(timeout, 100, 1000));
        byte[] pixels = await DecodeAsync(output);
        int white = 0;
        for (int index = 0; index < pixels.Length; index += 3)
        {
            if (pixels[index] > 200 && pixels[index + 1] > 200 && pixels[index + 2] > 200)
            {
                white++;
            }
        }

        Assert.True(white > 100, "Subtitle pixels were not rendered.");
        Assert.Empty(Directory.GetDirectories(directory.Path));
    }

    /// <summary>Checks unsupported execution metadata fails before an external encoder can launch.</summary>
    /// <returns>The asynchronous check.</returns>
    [Fact]
    [Trait("Execution", "Integration")]
    public async Task OldCatalogRejectsAnnotationsBeforeEncoderStartupAsync()
    {
        using var directory = new TemporaryDirectory();
        using var handler = new LoopbackHandler { HideExecution = true };
        using var http = new HttpClient(handler) { BaseAddress = new("http://diagnostics/") };
        await using var client = new UiAutomationDiagnosticsClient(http, await handler.Ready);
        UiRemoteTarget target = Assert.Single(await client.ListTargetsAsync());
        var options = new UiVideoRecordingOptions { Annotations = new(), FfmpegPath = "definitely-not-a-valid-ffmpeg" };
        await Assert.ThrowsAsync<NotSupportedException>(() => client.Page(target.Id).StartRecordingAsync(Path.Combine(directory.Path, "unsupported.webm"), options));
        Assert.Empty(Directory.GetFileSystemEntries(directory.Path));
    }

    private static UiVideoRecordingOptions Options() => new()
    {
        FfmpegPath = Environment.GetEnvironmentVariable("LUMYTE_TEST_FFMPEG") ?? "ffmpeg",
        Width = 16,
        Height = 16,
        SampleInterval = TimeSpan.FromMilliseconds(100),
        MaximumDuration = TimeSpan.FromSeconds(5),
    };

    private static async Task<byte[]> DecodeAsync(string path)
    {
        var start = new ProcessStartInfo(Options().FfmpegPath) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in new[] { "-v", "error", "-i", path, "-f", "rawvideo", "-pix_fmt", "rgb24", "pipe:1" })
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        Task<string> errors = process.StandardError.ReadToEndAsync(timeout.Token);
        using var bytes = new MemoryStream();
        await process.StandardOutput.BaseStream.CopyToAsync(bytes, timeout.Token);
        await process.WaitForExitAsync(timeout.Token);
        Assert.True(process.ExitCode == 0, await errors);
        return bytes.ToArray();
    }

    private sealed class FfmpegFactAttribute : FactAttribute
    {
        public FfmpegFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LUMYTE_TEST_FFMPEG")))
            {
                Skip = "Set LUMYTE_TEST_FFMPEG to a libvpx-enabled FFmpeg executable to run video integration checks.";
            }
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "lumyte-video-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; } = string.Empty;

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, true);
            }
        }
    }
}
