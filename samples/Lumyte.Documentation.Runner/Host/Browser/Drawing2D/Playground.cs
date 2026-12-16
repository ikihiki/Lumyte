using System.Numerics;
using System.Text.Json;
using Lumyte.Documentation.Examples;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.Documentation.Drawing2D.Browser;

/// <summary>One live, precompiled widget per canvas, independent of the fixed examples.</summary>
internal sealed class Playground
{
    private readonly Signal<PlaygroundOptions> _options = Signal.Create(new PlaygroundOptions());

    internal DrawingExample2D Create(string key) => key switch
    {
        "playground:button" => UiPreview.WithText(font =>
        {
            PlaygroundOptions p = _options.Value;
            Widget content = p.HasIcon
                ? Flex(
                    orientation: UiOrientation.Horizontal,
                    spacing: 6,
                    mainAxisAlignment: UiMainAxisAlignment.Center,
                    crossAxisAlignment: UiCrossAxisAlignment.Center,
                    with: [Align.Center(), Padding.All(p.Padding)])[
                    Icon(source: UiPreview.PlusIcon, size: 14, with: [Align.Center()]),
                    Text(value: p.Label, layoutProvider: font, with: [Align.Center()])]
                : Text(value: p.Label, layoutProvider: font, with: [Align.Center(), Padding.All(p.Padding)]);
            return Button(
                width: p.Width,
                height: p.Height,
                isEnabled: p.IsEnabled,
                automationName: p.Label,
                with: [Align.Center()])[
                Button.Background()[Rectangle(fill: Accent(p))],
                content];
        }),
        "playground:switch" => UiPreview.Show(() =>
        {
            PlaygroundOptions p = _options.Value;
            return Switch(
                isOn: p.IsOn,
                markSize: p.MarkSize,
                gap: 0,
                isEnabled: p.IsEnabled,
                trackColor: Accent(p),
                foreground: new SRgba<float>(0.14f, 0.23f, 0.29f, 1),
                onChanged: value => _options.Value = p with { IsOn = value },
                automationName: "通知",
                with: [Align.Center()]);
        }),
        "playground:check-box" => UiPreview.Show(() =>
        {
            PlaygroundOptions p = _options.Value;
            return CheckBox(
                isChecked: p.IsChecked,
                threeState: p.ThreeState,
                markSize: p.MarkSize,
                gap: 0,
                isEnabled: p.IsEnabled,
                trackColor: Accent(p),
                foreground: new SRgba<float>(0.89f, 0.96f, 0.94f, 1),
                onChanged: value => _options.Value = p with { IsChecked = value },
                automationName: "確認",
                with: [Align.Center()]);
        }),
        "playground:slider" => UiPreview.Show(() =>
        {
            PlaygroundOptions p = _options.Value;
            return Slider(
                value: p.Value,
                step: p.Step,
                width: p.Width,
                height: p.Height,
                orientation: p.Vertical ? UiOrientation.Vertical : UiOrientation.Horizontal,
                isReversed: p.IsReversed,
                trackColor: new SRgba<float>(0.64f, 0.70f, 0.73f, 1),
                thumbColor: Accent(p),
                isEnabled: p.IsEnabled,
                onChanged: value => _options.Value = p with { Value = value },
                automationName: "音量",
                with: [Align.Center()]);
        }),
        _ => throw new ArgumentException("Unknown playground.", nameof(key)),
    };

    internal void Update(DrawingExample2D example, string settings, double x, double y)
    {
        if (settings.Length != 0)
        {
            _options.Value = JsonSerializer.Deserialize(settings, BrowserJsonContext.Default.PlaygroundOptions)
                ?? throw new ArgumentException("Missing properties.", nameof(settings));
        }

        // A gesture uses the layout of the last presented frame, not an old hit rectangle.
        if (x >= 0 && y >= 0)
        {
            example.MovePointer(new Vector2((float)x, (float)y));
            example.Click();
        }
    }

    internal string Snapshot() => JsonSerializer.Serialize(_options.Peek(), BrowserJsonContext.Default.PlaygroundOptions);

    private static SRgba<float> Accent(PlaygroundOptions options) => new(options.Red, options.Green, options.Blue, 1);
}
