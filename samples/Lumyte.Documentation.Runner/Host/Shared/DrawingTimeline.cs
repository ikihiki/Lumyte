namespace Lumyte.Documentation.Examples;

/// <summary>Optional playback controls for a seekable drawing. All times are in seconds.</summary>
/// <param name="Duration">Finite duration of the lesson.</param>
/// <param name="Position">Reads the sampled time.</param>
/// <param name="Seek">Pauses and samples the requested time.</param>
/// <param name="SetSpeed">Changes playback rate without changing the current position.</param>
public sealed record DrawingTimeline(double Duration, Func<double> Position, Action<double> Seek, Action<double> SetSpeed);
