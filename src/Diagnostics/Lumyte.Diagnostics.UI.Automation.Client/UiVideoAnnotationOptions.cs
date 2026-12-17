namespace Lumyte.Diagnostics.UI.Automation.Client;

/// <summary>Configures sanitized annotations composited by the operator's FFmpeg/libass.</summary>
public sealed record UiVideoAnnotationOptions
{
    /// <summary>Gets the enabled annotation features.</summary>
    public UiVideoAnnotationFeatures Show { get; init; } = UiVideoAnnotationFeatures.ActionText | UiVideoAnnotationFeatures.AssertionText;

    /// <summary>Gets result visibility after receipt, 100 milliseconds to ten seconds; never delays input.</summary>
    public TimeSpan ResultDisplayDuration { get; init; } = TimeSpan.FromMilliseconds(800);

    internal void Validate()
    {
        if ((Show & ~(UiVideoAnnotationFeatures.ActionText | UiVideoAnnotationFeatures.AssertionText | UiVideoAnnotationFeatures.TargetOutline | UiVideoAnnotationFeatures.ClickIndicator | UiVideoAnnotationFeatures.PointerTrail)) != 0
            || ResultDisplayDuration < TimeSpan.FromMilliseconds(100) || ResultDisplayDuration > TimeSpan.FromSeconds(10))
        {
            throw new ArgumentOutOfRangeException(nameof(UiVideoAnnotationOptions));
        }
    }
}
