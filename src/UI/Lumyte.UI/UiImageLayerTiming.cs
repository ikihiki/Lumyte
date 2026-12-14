namespace Lumyte.UI;

/// <summary>Host timing and target size for a single layered drawing.</summary>
/// <param name="Started">Recording start timestamp.</param>
/// <param name="Submitted">Queue submission timestamp.</param>
/// <param name="Completed">GPU completion and cleanup timestamp.</param>
/// <param name="Width">Target pixel width.</param>
/// <param name="Height">Target pixel height.</param>
/// <param name="Updated">Whether any ordinary UI segment changed.</param>
/// <param name="RecordingMilliseconds">Time spent preparing ordinary UI segments.</param>
/// <param name="AppendMilliseconds">Time spent declaring graphics passes.</param>
public readonly record struct UiImageLayerTiming(long Started, long Submitted, long Completed, uint Width, uint Height, bool Updated, double RecordingMilliseconds, double AppendMilliseconds);
