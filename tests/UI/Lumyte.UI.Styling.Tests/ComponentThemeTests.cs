using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Collections;
using Lumyte.UI.Controls;
using Lumyte.UI.Media;
using Lumyte.UI.TextEditing;
using Xunit;
using Standard = Lumyte.UI.Compose;

namespace Lumyte.UI.Styling.Tests;

/// <summary>Checks component appearances through the standard construction and recording paths.</summary>
public sealed class ComponentThemeTests
{
    /// <summary>Every new entry resolves semantic defaults and overlays only specified properties.</summary>
    [Fact]
    public void ComponentEntriesResolveDefaultsAndPatches()
    {
        CheckDefaults<CheckBoxStyle>();
        CheckDefaults<RadioButtonStyle>();
        CheckDefaults<SwitchStyle>();
        CheckDefaults<ToggleButtonStyle>();
        CheckDefaults<SliderStyle>();
        CheckDefaults<RangeSliderStyle>();
        CheckDefaults<ScrollBarStyle>();
        CheckDefaults<MenuItemStyle>();
        CheckDefaults<ProgressBarStyle>();
        CheckDefaults<BusyIndicatorStyle>();
        CheckDefaults<TextBoxStyle>();
        CheckDefaults<ImeCandidateStyle>();
        CheckDefaults<CollectionItemStyle>();
        CheckDefaults<DataGridStyle>();
        CheckDefaults<ComboBoxStyle>();
        UiTheme theme = StandardThemes.Dark.With(SliderStyle.ThemeKey, new SliderStyle { CornerRadius = 7 });
        UiStyle scope = UiStyle.Empty.With(SliderStyle.ThemeKey, new SliderStyle { TrackColor = SRgba<float>.Red });
        SliderStyle resolved = UiComponentStyleState<SliderStyle>.Resolve(theme, scope, new() { ThumbColor = SRgba<float>.White });
        Assert.Equal(7, resolved.CornerRadius);
        Assert.Equal(SRgba<float>.Red, resolved.TrackColor);
        Assert.Equal(SRgba<float>.White, resolved.ThumbColor);
        Assert.Equal(theme.Colors.OnDisabledSurface, resolved.DisabledThumbColor);
    }

    /// <summary>Theme scopes and local patches affect both geometry and standard paint.</summary>
    [Fact]
    public void SelectionStyleUpdatesLayoutAndPaintWithoutReplacingElement()
    {
        Widget Build(float mark, float gap) => Standard.Theme(StandardThemes.Dark.With(CheckBoxStyle.ThemeKey, new() { MarkSize = mark, Gap = gap, CornerRadius = 3 }))[
            Standard.Stack()[Standard.CheckBox(style: new CheckBoxStyle { TrackColor = SRgba<float>.Red })[Standard.Rectangle(width: 10, height: 8)]]];
        using var surface = new UiSurface(Build(20, 5));
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        UiElement original = surface.RootElement.Children[0];
        Assert.Equal(new Vector2(35, 20), original.ContentSize);
        Assert.Equal(SRgba<float>.Red, Paint(Record(surface).GetCommands<FillRoundedRectCommand2D>(0, 1).Span[0].Paint));
        surface.Rebuild(Build(30, 7));
        surface.UpdateLayout();
        Assert.Same(original, surface.RootElement.Children[0]);
        Assert.Equal(new Vector2(47, 30), original.ContentSize);
    }

    /// <summary>State colors follow disabled, held, hovered, ordinary priority.</summary>
    [Fact]
    public void SelectionStatePaintInvalidatesRetainedDrawing()
    {
        using var surface = new UiSurface(Standard.CheckBox(width: 40, height: 30, style: new CheckBoxStyle()
        {
            TrackColor = SRgba<float>.Red,
            HoverTrackColor = SRgba<float>.Blue,
            PressedTrackColor = SRgba<float>.White,
        }));
        surface.SetViewport(new(100));
        Assert.Equal(SRgba<float>.Red, Paint(Record(surface).GetCommands<FillRoundedRectCommand2D>(0, 1).Span[0].Paint));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(2)));
        Assert.Equal(SRgba<float>.Blue, Paint(Record(surface).GetCommands<FillRoundedRectCommand2D>(0, 1).Span[0].Paint));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(2)));
        Assert.Equal(SRgba<float>.White, Paint(Record(surface).GetCommands<FillRoundedRectCommand2D>(0, 1).Span[0].Paint));
    }

    /// <summary>An appearance-only replacement retains an active slider gesture and accepted value.</summary>
    [Fact]
    public void SliderThemeChangeKeepsDrag()
    {
        Widget Build(UiTheme theme) => Standard.Theme(theme)[Standard.Slider(width: 100, height: 20)];
        using var surface = new UiSurface(Build(StandardThemes.Light));
        surface.SetViewport(new(200));
        surface.UpdateLayout();
        SliderElement element = Assert.IsType<SliderElement>(surface.RootElement);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(50, 10)));
        double value = element.Value;
        surface.Rebuild(Build(StandardThemes.Dark));
        surface.UpdateLayout();
        Assert.Same(element, surface.RootElement);
        Assert.Equal(value, element.Value);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(85, 10)));
        Assert.True(element.Value > value);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(85, 10)));
    }

    /// <summary>Selection colors and radius are used by the progress painter, not only stored.</summary>
    [Fact]
    public void ProgressUsesThemeAndLocalRadius()
    {
        UiTheme theme = StandardThemes.Dark.With(ProgressBarStyle.ThemeKey, new() { Foreground = SRgba<float>.Red });
        using var surface = new UiSurface(Standard.Theme(theme)[Standard.ProgressBar(value: 0.5, style: new ProgressBarStyle { CornerRadius = 2 })]);
        surface.SetViewport(new(200));
        FillRoundedRectCommand2D[] commands = Record(surface).GetCommands<FillRoundedRectCommand2D>(0, 2).ToArray();
        Assert.Equal(theme.Colors.DisabledSurface, Paint(commands[0].Paint));
        Assert.Equal(SRgba<float>.Red, Paint(commands[1].Paint));
        Assert.All(commands, command => Assert.Equal(2, command.Radius));
    }

    /// <summary>Invalid values are rejected at the immutable patch boundary.</summary>
    [Fact]
    public void InvalidAppearanceValuesAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CheckBoxStyle { Gap = -1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new SliderStyle { CornerRadius = float.NaN });
        Assert.Throws<ArgumentOutOfRangeException>(() => new ImeCandidateStyle { Padding = float.PositiveInfinity });
        Assert.Throws<ArgumentOutOfRangeException>(() => new TextStyle { Foreground = new(2, 0, 0, 1) });
    }

    /// <summary>Conflicting direct appearance parameters no longer compete with themes.</summary>
    [Fact]
    public void DeclarationsExposeOnlyAppearancePatches()
    {
        Assert.Null(typeof(Controls.Compose.Definitions.CheckBox).GetProperty("Foreground"));
        Assert.Null(typeof(Controls.Compose.Definitions.CheckBox).GetProperty("MarkSize"));
        Assert.Null(typeof(Controls.Compose.Definitions.Slider).GetProperty("TrackColor"));
        Assert.Null(typeof(Media.Compose.Definitions.ProgressBar).GetProperty("Background"));
        Assert.Null(typeof(Media.Compose.Definitions.BusyIndicator).GetProperty("Color"));
        Assert.NotNull(typeof(TextEditing.Compose.Definitions.NumericBox).GetProperty("Style"));
    }

    /// <summary>List items use the shared collection key without rewriting item templates.</summary>
    [Fact]
    public void CollectionSelectionBackgroundUsesSharedKey()
    {
        UiTheme theme = StandardThemes.Light.With(CollectionItemStyle.ThemeKey, new() { SelectedBackground = SRgba<float>.Red });
        using var surface = new UiSurface(Standard.Theme(theme)[Standard.ListBox<int>(
            items: new[] { 1 },
            keySelector: _ => "one",
            selectedKey: "one",
            itemTemplate: _ => Standard.SizedBox(width: 40, height: 20))]);
        surface.SetViewport(new(100));
        FillRectCommand2D command = Record(surface).GetCommands<FillRectCommand2D>(0, 1).Span[0];
        Assert.Equal(SRgba<float>.Red, Paint(command.Paint));
    }

    /// <summary>Local item patches override themes without changing the template or selection model.</summary>
    [Fact]
    public void ListLocalItemStyleOverridesTheme()
    {
        UiTheme theme = StandardThemes.Light.With(CollectionItemStyle.ThemeKey, new() { SelectedBackground = SRgba<float>.Red });
        using var surface = new UiSurface(Standard.Theme(theme)[Standard.ListBox<int>(
            items: new[] { 1 },
            keySelector: _ => "one",
            selectedKey: "one",
            itemStyle: new CollectionItemStyle { SelectedBackground = SRgba<float>.Blue },
            itemTemplate: _ => Standard.SizedBox(width: 40, height: 20))]);
        surface.SetViewport(new(100));
        FillRectCommand2D command = Record(surface).GetCommands<FillRectCommand2D>(0, 1).Span[0];
        Assert.Equal(SRgba<float>.Blue, Paint(command.Paint));
    }

    /// <summary>Text inherits a semantic foreground and an inner scope can override it.</summary>
    [Fact]
    public void TextForegroundFollowsThemeAndScope()
    {
        var provider = new CapturingTextProvider();
        Widget Build(bool local) => UiTextContext.Provide(provider, Standard.Theme(StandardThemes.Dark)[Standard.Style(new UiStyle { Text = new() { Foreground = local ? SRgba<float>.Red : null } })[Standard.Text(value: "Theme")]]);
        using var surface = new UiSurface(Build(false));
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        Assert.Equal(StandardThemes.Dark.Colors.OnSurface, provider.Style!.Foreground);
        UiElement original = surface.RootElement;
        surface.Rebuild(Build(true));
        surface.UpdateLayout();
        Assert.Same(original, surface.RootElement);
        Assert.Equal(SRgba<float>.Red, provider.Style!.Foreground);
    }

    /// <summary>Token changes reach layout and paint without replacing the control.</summary>
    [Fact]
    public void TokenUpdatesReachLayoutAndPaint()
    {
        var size = new ThemeToken<float>("App.MarkSize");
        var color = new ThemeToken<SRgba<float>>("App.Track");
        Widget Build(float mark, SRgba<float> fill) => Standard.Theme(StandardThemes.Light.With(size, mark).With(color, fill))[
            Standard.Stack()[Standard.CheckBox(style: new CheckBoxStyle { MarkSizeToken = size, Gap = 0, TrackColorToken = color })]];
        using var surface = new UiSurface(Build(20, SRgba<float>.Red));
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        UiElement original = surface.RootElement.Children[0];
        Assert.Equal(new Vector2(20), original.ContentSize);
        Assert.Equal(SRgba<float>.Red, Paint(Record(surface).GetCommands<FillRoundedRectCommand2D>(0, 1).Span[0].Paint));
        surface.Rebuild(Build(30, SRgba<float>.White));
        surface.UpdateLayout();
        Assert.Same(original, surface.RootElement.Children[0]);
        Assert.Equal(new Vector2(30), original.ContentSize);
        Assert.Equal(SRgba<float>.White, Paint(Record(surface).GetCommands<FillRoundedRectCommand2D>(0, 1).Span[0].Paint));
    }

    /// <summary>Token rebinding preserves an accepted slider value and active drag.</summary>
    [Fact]
    public void TokenUpdatesKeepSliderInputState()
    {
        Widget Build(SRgba<float> color) => Standard.Theme(StandardThemes.Light.With(ThemeTokens.Colors.Primary, color))[
            Standard.Slider(width: 100, height: 20)];
        using var surface = new UiSurface(Build(SRgba<float>.Red));
        surface.SetViewport(new(200));
        surface.UpdateLayout();
        SliderElement element = Assert.IsType<SliderElement>(surface.RootElement);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(50, 10)));
        double value = element.Value;
        surface.Rebuild(Build(SRgba<float>.White));
        surface.UpdateLayout();
        Assert.Same(element, surface.RootElement);
        Assert.Equal(value, element.Value);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(85, 10)));
        Assert.True(element.Value > value);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(85, 10)));
    }

    /// <summary>A failed reference resolution never publishes a partially updated appearance.</summary>
    [Fact]
    public void MissingTokenKeepsThePreviousAppearance()
    {
        var color = new ThemeToken<SRgba<float>>("App.Track");
        Widget Build(UiTheme theme) => Standard.Theme(theme)[Standard.CheckBox(style: new CheckBoxStyle { TrackColorToken = color })];
        using var surface = new UiSurface(Build(StandardThemes.Light.With(color, SRgba<float>.Red)));
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        UiElement original = surface.RootElement;
        Widget originalWidget = original.Widget;
        Assert.Equal(SRgba<float>.Red, Paint(Record(surface).GetCommands<FillRoundedRectCommand2D>(0, 1).Span[0].Paint));
        surface.Rebuild(Build(StandardThemes.Light));
        Assert.Throws<InvalidOperationException>(surface.UpdateLayout);
        Assert.Same(original, surface.RootElement);
        Assert.Same(originalWidget, original.Widget);
        Assert.Throws<InvalidOperationException>(() => Record(surface));
        surface.Rebuild(Build(StandardThemes.Light.With(color, SRgba<float>.Red)));
        surface.UpdateLayout();
        Assert.Same(original, surface.RootElement);
        Assert.Equal(SRgba<float>.Red, Paint(Record(surface).GetCommands<FillRoundedRectCommand2D>(0, 1).Span[0].Paint));
    }

    private static void CheckDefaults<T>()
        where T : class, IUiComponentStyle<T>, new()
    {
        T defaults = T.CreateDefault(StandardThemes.Dark);
        T standard = defaults.Overlay(StandardThemes.Dark.Get(T.ThemeKey, new T())).ResolveTokens(new ThemeResolver(StandardThemes.Dark));
        Assert.Equal(standard, UiComponentStyleState<T>.Resolve(StandardThemes.Dark, UiStyle.Empty));
        Assert.Equal(T.CreateDefault(LegacyThemes.Dark), UiComponentStyleState<T>.Resolve(LegacyThemes.Dark, UiStyle.Empty));
        Assert.Equal(defaults, defaults.Overlay(new T()));
        defaults.Validate();
    }

    private static SRgba<float> Paint(PaintGraph2D paint) => Assert.IsType<SolidPaintNode2D>(paint.Root).Color;

    private static DrawList2D Record(UiSurface surface)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        return canvas.End();
    }

    private sealed class CapturingTextProvider : ITextLayoutProvider
    {
        internal TextStyle? Style { get; private set; }

        public Lumyte.Graphics.Text.TextLayout2D CreateLayout(string value, float maximumWidth, TextStyle? style = null)
        {
            Style = style;
            return Lumyte.Graphics.Text.TextLayout2D.FromDrawings(value, default, default, 0, []);
        }
    }
}
