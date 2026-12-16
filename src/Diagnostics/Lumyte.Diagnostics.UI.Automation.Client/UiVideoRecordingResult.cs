namespace Lumyte.Diagnostics.UI.Automation.Client;

/// <summary>Describes a finalized operator-local WebM, not a game-side artifact.</summary>
/// <param name="Path">The absolute destination path.</param>
/// <param name="CapturedFrames">The number of distinct screenshot samples obtained.</param>
/// <param name="EncodedFrames">The output frame count including repeated samples.</param>
/// <param name="Duration">The encoded playback duration, including any final state frame.</param>
public sealed record UiVideoRecordingResult(string Path, long CapturedFrames, long EncodedFrames, TimeSpan Duration);
