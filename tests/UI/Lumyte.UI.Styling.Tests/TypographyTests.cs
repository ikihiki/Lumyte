using Xunit;

namespace Lumyte.UI.Styling.Tests;

/// <summary>Checks immutable typography values independently of engines and resources.</summary>
public sealed class TypographyTests
{
    /// <summary>Theme copies and typed component overrides preserve typography.</summary>
    [Fact]
    public void ComponentOverridesPreserveTypography()
    {
        UiTheme theme = StandardThemes.Light with { Typography = new() { Body = new() { FontFamily = "Example", FontSize = 20 } } };
        UiTheme changed = theme.With(new ThemeKey<string>(), "custom");
        Assert.Same(theme.Typography, changed.Typography);
        Assert.Equal(20, changed.Typography.Body.FontSize);
        Assert.Equal(15, TextStyle.Resolve(StandardThemes.Light, UiStyle.Empty).FontSize);
    }

    /// <summary>Local typography overrides keep unspecified inherited values.</summary>
    [Fact]
    public void FontOverridesMergeByProperty()
    {
        TextStyle result = new TextStyle { FontFamily = "Example", FontSize = 18, FontWeight = 600 }.Overlay(new() { FontSize = 12 });
        Assert.Equal("Example", result.FontFamily);
        Assert.Equal(12, result.FontSize);
        Assert.Equal(600, result.FontWeight);
    }

    /// <summary>General style snapshots merge text and typed component overrides without mutation.</summary>
    [Fact]
    public void GeneralStyleMergesTextAndTypedComponentValues()
    {
        var red = new Lumyte.Mathematics.Colors.SRgba<float>(1, 0, 0, 1);
        UiStyle outer = new UiStyle { Text = new() { FontSize = 18, FontWeight = 600 } }.With(Lumyte.UI.Controls.ButtonStyle.ThemeKey, new Lumyte.UI.Controls.ButtonStyle { Background = red, CornerRadius = 8 });
        UiStyle inner = new UiStyle { Text = new() { FontSize = 12 } }.With(Lumyte.UI.Controls.ButtonStyle.ThemeKey, new Lumyte.UI.Controls.ButtonStyle { CornerRadius = 2 });
        UiStyle merged = outer.Overlay(inner);
        Assert.Equal(12, merged.Text.FontSize);
        Assert.Equal(600, merged.Text.FontWeight);
        Lumyte.UI.Controls.ButtonStyle button = merged.Get(Lumyte.UI.Controls.ButtonStyle.ThemeKey, Lumyte.UI.Controls.ButtonStyle.Default);
        Assert.Equal(red, button.Background);
        Assert.Equal(2, button.CornerRadius);
        Assert.Equal(8, outer.Get(Lumyte.UI.Controls.ButtonStyle.ThemeKey, Lumyte.UI.Controls.ButtonStyle.Default).CornerRadius);
        Assert.Equal(merged, outer.Overlay(inner));
        Assert.Equal(merged.GetHashCode(), outer.Overlay(inner).GetHashCode());
        Assert.DoesNotContain(typeof(Lumyte.UI.Compose).GetMethods(), method => method.Name == "Font");
    }

    /// <summary>Rejects non-finite and non-positive font sizes before scope adoption.</summary>
    /// <param name="size">The invalid size.</param>
    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void InvalidTypographyIsRejected(float size) => Assert.Throws<ArgumentOutOfRangeException>(() => Compose.Style(new() { Text = new() { FontSize = size } }));
}
