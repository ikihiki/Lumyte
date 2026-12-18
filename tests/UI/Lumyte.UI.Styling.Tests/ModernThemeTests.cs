using System.Globalization;
using System.Text;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Collections;
using Lumyte.UI.Controls;
using Lumyte.UI.Media;
using Lumyte.UI.TextEditing;
using Xunit;
using static Lumyte.UI.Compose;

namespace Lumyte.UI.Styling.Tests;

/// <summary>Exercises modern theme bindings and exports actual control recordings.</summary>
public sealed class ModernThemeTests
{
    /// <summary>Shared tokens stay live and direct component patches still win.</summary>
    [Fact]
    public void TokensRemainOverridable()
    {
        UiTheme theme = ModernThemes.Light.With(ModernThemes.Radius, 13f)
            .With(ThemeTokens.Colors.Primary, SRgba<float>.Red);
        CheckBoxStyle style = UiComponentStyleState<CheckBoxStyle>.Resolve(theme, UiStyle.Empty);
        Assert.Equal(13, style.CornerRadius);
        Assert.Equal(SRgba<float>.Red, style.SelectedTrackColor);
        style = UiComponentStyleState<CheckBoxStyle>.Resolve(theme, UiStyle.Empty, new() { CornerRadius = 2 });
        Assert.Equal(2, style.CornerRadius);
        Assert.Equal(4, UiComponentStyleState<CheckBoxStyle>.Resolve(ModernThemes.Light, UiStyle.Empty).CornerRadius);
        Assert.NotEqual(ModernThemes.Light.Colors.Surface, ModernThemes.Dark.Colors.Surface);
    }

    /// <summary>Every standard component recipe is present and all noncircular corners share one token.</summary>
    [Fact]
    public void AllComponentRecipesUseTheSharedTheme()
    {
        foreach (UiTheme theme in new[] { ModernThemes.Light, ModernThemes.Dark })
        {
            UiTheme changed = theme.With(ModernThemes.Radius, 3f);
            Assert.Equal(3, changed.Get(ButtonStyle.ThemeKey, ButtonStyle.Default).ResolveTokens(new(changed)).CornerRadius);
            Assert.Equal(3, Resolve<CheckBoxStyle>(changed).CornerRadius);
            Assert.Equal(3, Resolve<SwitchStyle>(changed).CornerRadius);
            Assert.Equal(3, Resolve<ToggleButtonStyle>(changed).CornerRadius);
            Assert.Equal(3, Resolve<SliderStyle>(changed).CornerRadius);
            Assert.Equal(3, Resolve<RangeSliderStyle>(changed).CornerRadius);
            Assert.Equal(3, Resolve<ScrollBarStyle>(changed).CornerRadius);
            Assert.Equal(3, Resolve<ProgressBarStyle>(changed).CornerRadius);
            Assert.Equal(3, Resolve<ComboBoxStyle>(changed).CornerRadius);
            Assert.Equal(12, Resolve<RadioButtonStyle>(changed).CornerRadius);
            Resolve<CollectionItemStyle>(changed);
            Resolve<DataGridStyle>(changed);
            Resolve<TextBoxStyle>(changed);
            Resolve<ImeCandidateStyle>(changed);
            Resolve<MenuItemStyle>(changed);
            Resolve<BusyIndicatorStyle>(changed);
        }
    }

    /// <summary>Both palettes keep normal text and filled-button text readable.</summary>
    [Fact]
    public void TextContrastMeetsWcagAa()
    {
        foreach (UiTheme theme in new[] { ModernThemes.Light, ModernThemes.Dark })
        {
            Assert.True(Contrast(theme.Colors.Surface, theme.Colors.OnSurface) >= 4.5);
            Assert.True(Contrast(theme.Colors.Primary, theme.Colors.OnPrimary) >= 4.5);
            Assert.True(Contrast(new ThemeResolver(theme).Resolve(ModernThemes.AccentHover), theme.Colors.OnPrimary) >= 4.5);
            Assert.True(Contrast(new ThemeResolver(theme).Resolve(ModernThemes.AccentPressed), theme.Colors.OnPrimary) >= 4.5);
        }
    }

    /// <summary>Exports both palettes from standard component draw commands, not hand-drawn replicas.</summary>
    [Fact]
    public void ExportComponentOverview()
    {
        var svg = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='1320' height='1000' viewBox='0 0 1320 1000'>");
        svg.Append("<rect width='1320' height='1000' fill='#e8edf1'/>");
        Label(svg, 40, 48, "LUMYTE / MODERN COMPONENTS", "#172b36", 25);
        Label(svg, 40, 77, "Theme tokens · standard controls · CPU drawing recordings", "#566b78", 14);
        for (int palette = 0; palette < 2; palette++)
        {
            UiTheme theme = palette == 0 ? ModernThemes.Light : ModernThemes.Dark;
            float x = 30 + (palette * 650);
            string ink = Css(theme.Colors.OnSurface);
            svg.Append(CultureInfo.InvariantCulture, $"<rect x='{x}' y='105' width='630' height='865' rx='20' fill='{Css(theme.Colors.Surface)}'/>");
            Label(svg, x + 28, 149, palette == 0 ? "01 / LIGHT" : "02 / DARK", ink, 22);
            Label(svg, x + 28, 180, "Teal accent · 4px radius · 22px selection marks", ink, 13);
            string[] names = ["Button / default", "Button / hover", "Button / pressed", "CheckBox / off · on · mixed", "RadioButton / choice", "Switch / off · on", "ToggleButton / off · on", "Slider / 62%", "RangeSlider / 20–80%", "ProgressBar / 68%"];
            for (int row = 0; row < names.Length; row++)
            {
                float y = 215 + (row * 68);
                Label(svg, x + 28, y + 21, names[row], ink, 13);
                Widget control = row switch
                {
                    < 3 => Button(width: 230, height: 40),
                    3 => Stack(orientation: UiOrientation.Horizontal, spacing: 32)[CheckBox(isChecked: false), CheckBox(isChecked: true), CheckBox(isChecked: (bool?)null, threeState: true)],
                    4 => RadioGroup(selectedKey: "b")[RadioButton(key: "a"), RadioButton(key: "b")],
                    5 => Stack(orientation: UiOrientation.Horizontal, spacing: 32)[Switch(isOn: false), Switch(isOn: true)],
                    6 => Stack(orientation: UiOrientation.Horizontal, spacing: 32)[ToggleButton(isChecked: false), ToggleButton(isChecked: true)],
                    7 => Slider(width: 230, height: 12, value: 0.62),
                    8 => RangeSlider(width: 230, height: 12, value: new SliderRange(0.2, 0.8)),
                    _ => ProgressBar(width: 230, height: 10, value: 0.68),
                };
                using var surface = new UiSurface(Theme(theme)[Stack()[control]]);
                surface.SetViewport(new(230, 40));
                surface.UpdateLayout();
                if (row is 1 or 2)
                {
                    surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(100, 20)));
                }

                if (row == 2)
                {
                    surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(100, 20)));
                }

                var canvas = new Canvas2D();
                canvas.Begin();
                surface.Record(canvas);
                DrawList2D drawing = canvas.End();
                Assert.NotEmpty(drawing.Commands);
                svg.Append(CultureInfo.InvariantCulture, $"<g transform='translate({x + 352} {y})'>");
                foreach (DrawingCommand2D command in drawing.Commands)
                {
                    if (command is StrokePathCommand2D stroke)
                    {
                        var path = new StringBuilder();
                        foreach (PathSegment2D segment in stroke.Path.Segments)
                        {
                            path.Append(segment.Verb switch
                            {
                                PathVerb2D.Move => FormattableString.Invariant($"M{segment.P0.X} {segment.P0.Y}"),
                                PathVerb2D.Line => FormattableString.Invariant($"L{segment.P0.X} {segment.P0.Y}"),
                                PathVerb2D.Cubic => FormattableString.Invariant($"C{segment.P0.X} {segment.P0.Y} {segment.P1.X} {segment.P1.Y} {segment.P2.X} {segment.P2.Y}"),
                                PathVerb2D.Quadratic => FormattableString.Invariant($"Q{segment.P0.X} {segment.P0.Y} {segment.P1.X} {segment.P1.Y}"),
                                _ => "Z",
                            });
                        }

                        System.Numerics.Matrix3x2 transform = stroke.State.Transform;
                        SRgba<float> strokeColor = Assert.IsType<SolidPaintNode2D>(stroke.Paint.Root).Color;
                        svg.Append(CultureInfo.InvariantCulture, $"<path d='{path}' fill='none' stroke='{Css(strokeColor)}' stroke-width='{stroke.Style.Width}' transform='matrix({transform.M11} {transform.M12} {transform.M21} {transform.M22} {transform.M31} {transform.M32})'/>");
                        continue;
                    }

                    FillRoundedRectCommand2D rect = Assert.IsType<FillRoundedRectCommand2D>(command);
                    SRgba<float> color = Assert.IsType<SolidPaintNode2D>(rect.Paint.Root).Color;
                    System.Numerics.Matrix3x2 t = rect.State.Transform;
                    svg.Append(CultureInfo.InvariantCulture, $"<rect x='{rect.Rect.X}' y='{rect.Rect.Y}' width='{rect.Rect.Width}' height='{rect.Rect.Height}' rx='{rect.Radius}' fill='{Css(color)}' transform='matrix({t.M11} {t.M12} {t.M21} {t.M22} {t.M31} {t.M32})'/>");
                }

                svg.Append("</g>");
                if (row < 3)
                {
                    Label(svg, x + 439, y + 25, "Continue", Css(theme.Colors.OnPrimary), 14);
                }
            }

            Label(svg, x + 28, 938, "Shared semantic colors + typed component recipes", ink, 13);
        }

        svg.Append("</svg>");
        string? directory = Environment.GetEnvironmentVariable("LUMYTE_THEME_CAPTURE");
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "modern-components.svg"), svg.ToString());
        }
    }

    private static T Resolve<T>(UiTheme theme)
        where T : class, IUiComponentStyle<T>, new()
    {
        T fallback = new();
        Assert.NotSame(fallback, theme.Get(T.ThemeKey, fallback));
        T resolved = UiComponentStyleState<T>.Resolve(theme, UiStyle.Empty);
        resolved.Validate();
        return resolved;
    }

    private static double Contrast(SRgba<float> a, SRgba<float> b)
    {
        static double Linear(float c) => c <= 0.04045f ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        static double Luminance(SRgba<float> c) => (0.2126 * Linear(c.R)) + (0.7152 * Linear(c.G)) + (0.0722 * Linear(c.B));
        double left = Luminance(a);
        double right = Luminance(b);
        return (Math.Max(left, right) + 0.05) / (Math.Min(left, right) + 0.05);
    }

    private static string Css(SRgba<float> c) => string.Create(CultureInfo.InvariantCulture, $"rgb({c.R * 255:F0},{c.G * 255:F0},{c.B * 255:F0})");

    private static void Label(StringBuilder svg, float x, float y, string value, string color, int size) =>
        svg.Append(CultureInfo.InvariantCulture, $"<text x='{x}' y='{y}' fill='{color}' font-family='DejaVu Sans,sans-serif' font-size='{size}'>{value}</text>");
}
