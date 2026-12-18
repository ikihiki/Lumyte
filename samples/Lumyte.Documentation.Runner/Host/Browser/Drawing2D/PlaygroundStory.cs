namespace Lumyte.Documentation.Drawing2D.Browser;

internal sealed record PlaygroundStory(string Name, bool Light, string Source, string Component, string[] Fixed, PlaygroundField[] Fields, bool Vector = false);
