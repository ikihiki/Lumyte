namespace Lumyte.Documentation.Drawing2D.Browser;

internal sealed record PlaygroundField(
    string Name,
    string Type,
    string Owner,
    string Kind,
    bool Nullable,
    bool Explicit,
    string? Default,
    string? Initial,
    string[] Choices);
