using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Controls;
using Lumyte.UI.TextEditing;
using Xunit;
using static Lumyte.UI.Compose;

namespace Lumyte.UI.Styling.Tests;

/// <summary>Checks state contrast and the shared chrome of all TextBox-derived editor types.</summary>
public sealed class ModernStateAuditTests
{
    /// <summary>Selection marks remain readable in normal, hover, pressed and disabled states.</summary>
    [Fact]
    public void SelectionStateContrastRemainsReadable()
    {
        foreach (UiTheme theme in new[] { ModernThemes.Light, ModernThemes.Dark })
        {
            CheckBoxStyle check = UiComponentStyleState<CheckBoxStyle>.Resolve(theme, UiStyle.Empty);
            RadioButtonStyle radio = UiComponentStyleState<RadioButtonStyle>.Resolve(theme, UiStyle.Empty);
            SwitchStyle toggle = UiComponentStyleState<SwitchStyle>.Resolve(theme, UiStyle.Empty);
            ToggleButtonStyle button = UiComponentStyleState<ToggleButtonStyle>.Resolve(theme, UiStyle.Empty);
            Check(check.Foreground, check.SelectedTrackColor, check.HoverTrackColor, check.PressedTrackColor);
            Check(radio.Foreground, radio.SelectedTrackColor, radio.HoverTrackColor, radio.PressedTrackColor);
            Check(toggle.Foreground, toggle.SelectedTrackColor, toggle.HoverTrackColor, toggle.PressedTrackColor);
            Check(button.Foreground, button.SelectedTrackColor, button.HoverTrackColor, button.PressedTrackColor);
            Assert.True(ModernThemeTests.Contrast(check.DisabledForeground!.Value, check.DisabledTrackColor!.Value) >= 3);
        }
    }

    /// <summary>All editor implementations get themed chrome and keep their element and document across a theme change.</summary>
    /// <param name="kind">The concrete editor declaration.</param>
    [Theory]
    [InlineData("text")]
    [InlineData("area")]
    [InlineData("password")]
    [InlineData("numeric")]
    [InlineData("date")]
    [InlineData("time")]
    public void EditorChromeUpdatesWithoutReplacingEditor(string kind)
    {
        Widget declaration = kind switch
        {
            "text" => TextBox(),
            "area" => TextArea(),
            "password" => PasswordBox(),
            "numeric" => NumericBox(),
            "date" => DatePicker(),
            _ => TimePicker(),
        };
        Widget Build(UiTheme theme) => Theme(theme)[SizedBox(width: 160, height: 40)[declaration]];
        using var surface = new UiSurface(Build(ModernThemes.Light));
        surface.SetViewport(new(160, 40));
        surface.UpdateLayout();
        TextBoxElement element = Assert.IsAssignableFrom<TextBoxElement>(surface.RootElement.Children[0]);
        Lumyte.TextEditing.TextDocument document = element.Document;
        FillRoundedRectCommand2D light = Record(surface).Commands.OfType<FillRoundedRectCommand2D>().First();
        Assert.Equal(4, light.Radius);
        Assert.True(surface.TryFocus(element));
        Assert.Equal(ModernThemes.Light.Colors.Primary, Color(Record(surface).Commands.OfType<StrokePathCommand2D>().First().Paint));
        surface.Rebuild(Build(ModernThemes.Dark));
        surface.UpdateLayout();
        Assert.Same(element, surface.RootElement.Children[0]);
        Assert.Same(document, element.Document);
        Assert.Same(element, surface.FocusedElement);
        FillRoundedRectCommand2D dark = Record(surface).Commands.OfType<FillRoundedRectCommand2D>().First();
        Assert.NotEqual(Color(light.Paint), Color(dark.Paint));
    }

    /// <summary>Explicit empty replacement slots still hide all default chrome, while old themes stay transparent.</summary>
    [Fact]
    public void ExplicitBackgroundAndLegacyThemesRemainCompatible()
    {
        using var surface = new UiSurface(Theme(LegacyThemes.Light)[TextBox()]);
        surface.SetViewport(new(100, 40));
        surface.UpdateLayout();
        Assert.Empty(Record(surface).Commands);
        surface.Rebuild(Theme(ModernThemes.Light)[TextBox()[TextBox.Background()[Array.Empty<Widget>()]]]);
        surface.UpdateLayout();
        Assert.Empty(Record(surface).Commands);
    }

    /// <summary>Modern editor spacing resolves shared tokens, while fixed local zero can remove the inset.</summary>
    [Fact]
    public void EditorSpacingResolvesThemeAndLocalOverrides()
    {
        var centered = new ThemeToken<bool>("Test.Editor.Centered");
        UiTheme theme = ModernThemes.Light.With(ModernThemes.InputHorizontalPadding, 14f).With(centered, false);
        TextBoxStyle inherited = UiComponentStyleState<TextBoxStyle>.Resolve(theme, UiStyle.Empty);
        Assert.Equal(14, inherited.ContentPaddingHorizontal);
        Assert.Equal(6, inherited.ContentPaddingVertical);
        Assert.True(inherited.CenterSingleLine);
        TextBoxStyle local = UiComponentStyleState<TextBoxStyle>.Resolve(theme, UiStyle.Empty, new()
        {
            ContentPaddingHorizontal = 0,
            ContentPaddingHorizontalToken = ModernThemes.InputHorizontalPadding,
            CenterSingleLineToken = centered,
        });
        Assert.Equal(0, local.ContentPaddingHorizontal);
        Assert.False(local.CenterSingleLine);
    }

    /// <summary>Editor insets reject negative and nonfinite dimensions before adoption.</summary>
    /// <param name="value">An invalid inset.</param>
    [Theory]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void EditorSpacingRejectsInvalidValues(float value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TextBoxStyle { ContentPaddingHorizontal = value });
        Assert.Throws<ArgumentOutOfRangeException>(() => new TextBoxStyle { ContentPaddingVertical = value });
    }

    /// <summary>Applications need no theme scope to obtain standard editor chrome and spacing.</summary>
    [Fact]
    public void UnscopedEditorUsesStandardAppearance()
    {
        using var surface = new UiSurface(TextBox());
        surface.SetViewport(new(160, 40));
        surface.UpdateLayout();
        TextBoxElement editor = Assert.IsType<TextBoxElement>(surface.RootElement);
        Assert.Equal(10, editor.TextViewport.X);
        Assert.Equal(6, editor.TextViewport.Y);
        FillRoundedRectCommand2D background = Record(surface).Commands.OfType<FillRoundedRectCommand2D>().First();
        Assert.Equal(4, background.Radius);
        Assert.Equal(new ThemeResolver(StandardThemes.Light).Resolve(StandardAppearance.Raised), Color(background.Paint));
        Assert.True(UiComponentStyleState<TextBoxStyle>.Resolve(StandardThemes.Light, UiStyle.Empty).CenterSingleLine);
    }

    private static void Check(SRgba<float>? foreground, params SRgba<float>?[] backgrounds)
    {
        foreach (SRgba<float>? background in backgrounds)
        {
            Assert.True(ModernThemeTests.Contrast(foreground!.Value, background!.Value) >= 4.5);
        }
    }

    private static DrawList2D Record(UiSurface surface)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        return canvas.End();
    }

    private static SRgba<float> Color(PaintGraph2D paint) => Assert.IsType<SolidPaintNode2D>(paint.Root).Color;
}
