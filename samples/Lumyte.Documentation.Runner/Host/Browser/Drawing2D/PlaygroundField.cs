namespace Lumyte.Documentation.Drawing2D.Browser;

internal sealed record PlaygroundField(
    string Name,
    string Type,
    string Owner,
    string Kind,
    bool Nullable,
    bool Explicit,
    bool Required,
    string? Default,
    string? Initial,
    string[] Choices);
