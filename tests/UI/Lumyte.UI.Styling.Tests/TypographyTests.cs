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
        Assert.Equal(16, StandardThemes.Light.Typography.Body.FontSize);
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

    /// <summary>Rejects non-finite and non-positive font sizes before scope adoption.</summary>
    /// <param name="size">The invalid size.</param>
    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void InvalidTypographyIsRejected(float size) => Assert.Throws<ArgumentOutOfRangeException>(() => Compose.Font(new() { FontSize = size }));
}
