namespace Lumyte.UI.Automation;

/// <summary>Pixels with optional metadata copied during the same owner-thread drawing operation.</summary>
/// <param name="Png">The completed PNG.</param>
/// <param name="Snapshot">The snapshot from Record, or null if the host cannot guarantee the association.</param>
public sealed record UiAutomationCapturedFrame(byte[] Png, UiAutomationSnapshot? Snapshot);
