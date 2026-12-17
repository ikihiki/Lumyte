namespace Lumyte.UI.Automation;

/// <summary>Optionally returns detached metadata from the same synchronous Record as the captured pixels.</summary>
public interface IUiAutomationFrameScreenshotHost : IUiAutomationScreenshotHost
{
    /// <summary>Captures pixels and their actual drawing metadata, not a later semantic observation.</summary>
    /// <param name="cancellationToken">Cancels the request without shortening GPU resource lifetime.</param>
    /// <returns>Caller-owned pixels and optional trustworthy frame metadata.</returns>
    ValueTask<UiAutomationCapturedFrame> CaptureFrameAsync(CancellationToken cancellationToken = default);
}
