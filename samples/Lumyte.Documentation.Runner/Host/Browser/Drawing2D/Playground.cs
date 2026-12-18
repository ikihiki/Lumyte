using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Lumyte.Documentation.Examples;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI.Controls;

namespace Lumyte.Documentation.Drawing2D.Browser;

/// <summary>State for one compiled story. Only parameter values cross the JS boundary.</summary>
internal sealed partial class Playground
{
    private readonly Signal<Dictionary<string, string?>> _values;
    private Action? _applyDrawing;
    private Action? _captureDrawing;

    internal Playground(string key)
    {
        PlaygroundStory story = Describe(key);
        _values = Signal.Create(story.Fields.ToDictionary(field => field.Name, field => field.Initial, StringComparer.Ordinal));
        Light = story.Light;
    }

    internal Playground(string key, Lumyte.UI.Styling.UiTheme? theme)
        : this(key)
    {
        GalleryTheme = theme;
    }

    internal Lumyte.UI.Styling.UiTheme? GalleryTheme { get; }

    internal SRgba<float> GalleryBackground => new Lumyte.UI.Styling.ThemeResolver(GalleryTheme ?? Lumyte.UI.ModernThemes.Light).Resolve(Lumyte.UI.ModernThemes.Raised);

    internal SRgba<float> GallerySelection => new Lumyte.UI.Styling.ThemeResolver(GalleryTheme ?? Lumyte.UI.ModernThemes.Light).Resolve(Lumyte.UI.ModernThemes.Selection);

    internal SRgba<float> GalleryPrimary => (GalleryTheme ?? Lumyte.UI.ModernThemes.Light).Colors.Primary;

    internal bool Light { get; }

    internal static string? Format(object? value) => value switch
    {
        null => null,
        bool flag => flag ? "true" : "false",
        SRgba<float> c => FormattableString.Invariant($"{c.R:R},{c.G:R},{c.B:R},{c.A:R}"),
        SliderRange range => FormattableString.Invariant($"{range.Lower:R},{range.Upper:R}"),
        Vector2 size => FormattableString.Invariant($"{size.X:R},{size.Y:R}"),
        IReadOnlyList<string> keys => string.Join(",", keys),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture),
    };

    internal bool IsNull(string name) => _values.Value[name] is null;

    internal string Text(string name) => _values.Value[name] ?? string.Empty;

    internal bool Boolean(string name) => bool.Parse(Text(name));

    internal float Number(string name) => float.Parse(Text(name), CultureInfo.InvariantCulture);

    internal double Real(string name) => double.Parse(Text(name), CultureInfo.InvariantCulture);

    internal int Integer(string name) => int.Parse(Text(name), CultureInfo.InvariantCulture);

    internal SliderRange Range(string name)
    {
        string[] parts = Text(name).Split(',');
        return new(double.Parse(parts[0], CultureInfo.InvariantCulture), double.Parse(parts[1], CultureInfo.InvariantCulture));
    }

    internal Vector2 Size(string name)
    {
        string[] parts = Text(name).Split(',');
        return new(float.Parse(parts[0], CultureInfo.InvariantCulture), float.Parse(parts[1], CultureInfo.InvariantCulture));
    }

    internal string[] Strings(string name) => Text(name).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    internal SRgba<float> Color(string name)
    {
        string[] parts = Text(name).Split(',');
        return new(Read(parts[0]), Read(parts[1]), Read(parts[2]), Read(parts[3]));

        static float Read(string part) => float.Parse(part, CultureInfo.InvariantCulture);
    }

    internal void Change(string name, object? value) =>
        _values.Value = new Dictionary<string, string?>(_values.Peek(), StringComparer.Ordinal) { [name] = Format(value) };

    internal void BindDrawing(Action apply, Action capture)
    {
        _applyDrawing = apply;
        _captureDrawing = capture;
    }

    internal void Update(DrawingExample2D example, string settings, double x, double y)
    {
        if (settings.Length != 0)
        {
            _values.Value = JsonSerializer.Deserialize(settings, BrowserJsonContext.Default.Values)
                ?? throw new ArgumentException("Missing properties.", nameof(settings));
            _applyDrawing?.Invoke();
        }

        if (x >= 0 && y >= 0)
        {
            example.MovePointer(new Vector2((float)x, (float)y));
            example.Click();
            _captureDrawing?.Invoke();
        }
    }

    internal string Snapshot() => JsonSerializer.Serialize(_values.Peek(), BrowserJsonContext.Default.Values);
}
