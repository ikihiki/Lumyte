using Lumyte.Mathematics.Colors;
using Lumyte.UI.Controls;
using Xunit;

namespace Lumyte.UI.Styling.Tests;

/// <summary>Checks typed alias resolution, scope precedence and appearance adoption.</summary>
public sealed class ThemeTokenTests
{
    /// <summary>Shared aliases are resolved at use sites rather than copied when styles are built.</summary>
    [Fact]
    public void AliasesUseTheCurrentScope()
    {
        var accent = new ThemeToken<SRgba<float>>("App.Accent");
        var alias = new ThemeToken<SRgba<float>>("App.Slider");
        UiTheme theme = StandardThemes.Dark.With(accent, SRgba<float>.Red)
            .With(alias, ThemeValue<SRgba<float>>.Reference(accent))
            .With(SliderStyle.ThemeKey, new() { ThumbColorToken = alias });
        UiStyle scope = UiStyle.Empty.With(accent, SRgba<float>.White);
        Assert.Equal(SRgba<float>.Red, UiComponentStyleState<SliderStyle>.Resolve(theme, UiStyle.Empty).ThumbColor);
        Assert.Equal(SRgba<float>.White, UiComponentStyleState<SliderStyle>.Resolve(theme, scope).ThumbColor);
        Assert.Equal(SRgba<float>.Red, new ThemeResolver(theme).Resolve(accent));
    }

    /// <summary>Fixed and referenced values obey the same property-wise overlay rules.</summary>
    [Fact]
    public void LocalReferencesOverrideInheritedFixedValues()
    {
        var radius = new ThemeToken<float>("App.Radius");
        UiTheme theme = StandardThemes.Light.With(radius, 9f)
            .With(SliderStyle.ThemeKey, new() { CornerRadius = 2 });
        UiStyle scope = UiStyle.Empty.With(SliderStyle.ThemeKey, new() { CornerRadiusToken = radius });
        Assert.Equal(9, UiComponentStyleState<SliderStyle>.Resolve(theme, scope).CornerRadius);
        Assert.Equal(0, UiComponentStyleState<SliderStyle>.Resolve(theme, scope, new() { CornerRadius = 0 }).CornerRadius);
        Assert.Equal(3, UiComponentStyleState<SliderStyle>.Resolve(theme, scope, new() { CornerRadius = 3, CornerRadiusToken = radius }).CornerRadius);
    }

    /// <summary>Names are diagnostics only and null is never confused with a zero fixed value.</summary>
    [Fact]
    public void TokensHaveTypedObjectIdentity()
    {
        var first = new ThemeToken<float>("Size");
        var second = new ThemeToken<float>("Size");
        UiTheme theme = StandardThemes.Light.With(first, 0f).With(second, 12f);
        Assert.Equal(0, new ThemeResolver(theme).Resolve(first));
        Assert.Equal(12, new ThemeResolver(theme).Resolve(second));
        Assert.Throws<InvalidOperationException>(() => new ThemeResolver(StandardThemes.Light).Resolve(first));
    }

    /// <summary>Cycles and missing aliases explain the full token path.</summary>
    [Fact]
    public void InvalidGraphsHaveActionableDiagnostics()
    {
        var a = new ThemeToken<float>("A");
        var b = new ThemeToken<float>("B");
        UiTheme missing = StandardThemes.Light.With(a, ThemeValue<float>.Reference(b));
        Assert.Contains("A -> B", Assert.Throws<InvalidOperationException>(() => new ThemeResolver(missing).Resolve(a)).Message);
        UiTheme cycle = missing.With(b, ThemeValue<float>.Reference(a));
        Assert.Contains("A -> B -> A", Assert.Throws<InvalidOperationException>(() => new ThemeResolver(cycle).Resolve(a)).Message);
    }

    /// <summary>Only actually used references are resolved and resolved dimensions are validated.</summary>
    [Fact]
    public void UnusedBindingsDoNotFailAndInvalidResolvedDimensionsAreRejected()
    {
        var radius = new ThemeToken<float>("Radius");
        SliderStyle style = new() { CornerRadius = 4, CornerRadiusToken = radius };
        Assert.Equal(4, UiComponentStyleState<SliderStyle>.Resolve(StandardThemes.Light, UiStyle.Empty, style).CornerRadius);
        Assert.Throws<ArgumentOutOfRangeException>(() => UiComponentStyleState<SliderStyle>.Resolve(
            StandardThemes.Light.With(radius, -1f), UiStyle.Empty, new() { CornerRadiusToken = radius }));
    }

    /// <summary>Semantic color tokens affect existing default styles and convenience reads.</summary>
    [Fact]
    public void SemanticTokensAreNotDuplicatedColorStores()
    {
        UiTheme theme = StandardThemes.Light.With(ThemeTokens.Colors.Primary, SRgba<float>.Red);
        Assert.Equal(SRgba<float>.Red, theme.Colors.Primary);
        Assert.Equal(SRgba<float>.Red, UiComponentStyleState<SliderStyle>.Resolve(theme, UiStyle.Empty).ThumbColor);
        SliderStyle scoped = UiComponentStyleState<SliderStyle>.Resolve(theme, UiStyle.Empty.With(ThemeTokens.Colors.Primary, SRgba<float>.White));
        Assert.Equal(SRgba<float>.White, scoped.ThumbColor);
    }

    /// <summary>Typography resolves size, family, weight, spacing and colors without owning resources.</summary>
    [Fact]
    public void TypographyUsesTheSameTokenEnvironment()
    {
        var family = new ThemeToken<string>("Family");
        UiTheme theme = StandardThemes.Light.With(ThemeTokens.Typography.FontSize, 22f).With(family, "Example");
        var scope = new UiStyle { Text = new() { FontFamilyToken = family, ForegroundToken = ThemeTokens.Colors.Primary } };
        var text = TextStyle.Resolve(theme, scope);
        Assert.Equal(22, text.FontSize);
        Assert.Equal("Example", text.FontFamily);
        Assert.Equal(theme.Colors.Primary, text.Foreground);
        Assert.Equal(30, TextStyle.Resolve(theme, scope.Overlay(new() { Text = new() { FontSize = 30 } })).FontSize);
    }

    /// <summary>Snapshots compare token content rather than allocation order.</summary>
    [Fact]
    public void ScopeEqualityIncludesBindings()
    {
        var a = new ThemeToken<float>("A");
        var b = new ThemeToken<float>("B");
        UiStyle left = UiStyle.Empty.With(a, 1f).With(b, 2f);
        UiStyle right = UiStyle.Empty.With(b, 2f).With(a, 1f);
        Assert.Equal(left, right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
        Assert.NotEqual(left, right.With(a, 3f));
        Assert.Equal(3, new ThemeResolver(StandardThemes.Light, left.Overlay(right.With(a, 3f))).Resolve(a));
    }
}
