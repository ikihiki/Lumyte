namespace Lumyte.Diagnostics.UI.Automation.Client;

/// <summary>Bounds client-side screenshot sampling and optional FFmpeg encoding.</summary>
public sealed record UiVideoRecordingOptions
{
    /// <summary>Gets optional annotations; null preserves the original unannotated path.</summary>
    public UiVideoAnnotationOptions? Annotations { get; init; }

    /// <summary>Gets the operator-local executable path. No executable is launched in the game.</summary>
    public string FfmpegPath { get; init; } = "ffmpeg";

    /// <summary>Gets the constant output rate, 1 to 60. Slow captures repeat the previous image.</summary>
    public int FramesPerSecond { get; init; } = 30;

    /// <summary>Gets the minimum delay between sequential captures, 100 milliseconds to 10 seconds.</summary>
    public TimeSpan SampleInterval { get; init; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Gets the sampling duration cap after the first capture, at most ten minutes; explicit stop appends a final frame.</summary>
    public TimeSpan MaximumDuration { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>Gets the even output width, 2 to 3840; differing source sizes are letterboxed.</summary>
    public int Width { get; init; } = 1280;

    /// <summary>Gets the even output height, 2 to 2160.</summary>
    public int Height { get; init; } = 720;

    /// <summary>Gets the output byte budget, checked after writes and before publishing.</summary>
    public long MaximumOutputBytes { get; init; } = 64 * 1024 * 1024;

    /// <summary>Gets the per-write and finalization timeout, one second to one minute.</summary>
    public TimeSpan EncoderTimeout { get; init; } = TimeSpan.FromSeconds(10);

    internal void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(FfmpegPath);
        Annotations?.Validate();
        if (FramesPerSecond is < 1 or > 60 || Width is < 2 or > 3840 || Height is < 2 or > 2160
            || Width % 2 != 0 || Height % 2 != 0 || MaximumOutputBytes is < 1 or > 1024L * 1024 * 1024
            || SampleInterval < TimeSpan.FromMilliseconds(100) || SampleInterval > TimeSpan.FromSeconds(10)
            || MaximumDuration <= TimeSpan.Zero || MaximumDuration > TimeSpan.FromMinutes(10)
            || EncoderTimeout < TimeSpan.FromSeconds(1) || EncoderTimeout > TimeSpan.FromMinutes(1))
        {
            throw new ArgumentOutOfRangeException(nameof(UiVideoRecordingOptions), "Recording settings exceed supported bounds.");
        }
    }
}
