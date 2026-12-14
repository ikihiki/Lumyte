using Lumyte.Graphics.Pipelines;

namespace Lumyte.UI.Application;

/// <summary>Enqueues the prepared preview once, immediately before the host submits its composition pass.</summary>
/// <param name="attempt">Single-use queue tracker to pass through to the submission.</param>
/// <returns>The lifetime of the submitted work.</returns>
internal delegate ValueTask<UiPreviewSubmission> UiPreviewSubmit(GraphicsSubmissionAttempt attempt);
