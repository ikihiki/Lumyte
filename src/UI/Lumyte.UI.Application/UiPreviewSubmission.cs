namespace Lumyte.UI.Application;

/// <summary>Tracks work already submitted on the same queue as the presentation pass.</summary>
/// <param name="Completion">The completion and cleanup of the preview.</param>
internal readonly record struct UiPreviewSubmission(Task Completion);
