namespace Lumyte.Documentation.Examples;

internal sealed record AudioTrack(string Label, string State, long Position, long Frames, int Rate, float Gain, bool Loop);
