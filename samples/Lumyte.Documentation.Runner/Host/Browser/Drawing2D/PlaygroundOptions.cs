namespace Lumyte.Documentation.Drawing2D.Browser;

// Only values cross the JS boundary. Neither the snippet nor label text is executed.
internal sealed record PlaygroundOptions
{
    public string Label { get; init; } = "保存";

    public float Width { get; init; } = 86;

    public float Height { get; init; } = 38;

    public float Padding { get; init; }

    public bool HasIcon { get; init; }

    public float Red { get; init; }

    public float Green { get; init; }

    public float Blue { get; init; }

    public bool IsEnabled { get; init; } = true;

    public float MarkSize { get; init; } = 22;

    public bool IsOn { get; init; }

    public bool? IsChecked { get; init; }

    public bool ThreeState { get; init; }

    public double Value { get; init; }

    public double Step { get; init; } = 0.01;

    public bool Vertical { get; init; }

    public bool IsReversed { get; init; }
}
