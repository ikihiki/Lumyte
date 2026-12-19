namespace Lumyte.Documentation.Drawing2D.Browser;

internal sealed record BrowserState(float X, float Y, float Red, float Green, float Blue, int Revision, int Frames, bool Timed, bool Playing, string? Caption, double Duration, double Position, string? OptionLabel, MotionShape[]? Shapes, bool AcceptsInput, bool CaptureNavigation);
