using System.Globalization;
using System.Text;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Controls;
using Xunit;
using static Lumyte.UI.Compose;

namespace Lumyte.UI.Styling.Tests;

/// <summary>Exercises themed composite surfaces through public declarations and retained recording.</summary>
public sealed class CompositeSurfaceThemeTests
{
    /// <summary>Each newly themed surface paints and responds to theme replacement without remounting.</summary>
    /// <param name="kind">The composite control identity.</param>
    [Theory]
    [InlineData("expander")]
    [InlineData("tabs")]
    [InlineData("menu")]
    [InlineData("dialog")]
    [InlineData("toast")]
    public void CompositeSurfacesTrackThemeChanges(string kind)
    {
        Widget Build(UiTheme theme) => Theme(theme)[Create(kind)];
        using var surface = new UiSurface(Build(ModernThemes.Light));
        surface.SetViewport(new(260, 120));
        surface.UpdateLayout();
        UiElement original = surface.RootElement;
        DrawList2D light = Record(surface);
        Assert.NotEmpty(light.Commands);
        surface.Rebuild(Build(ModernThemes.Dark));
        surface.UpdateLayout();
        Assert.Same(original, surface.RootElement);
        DrawList2D dark = Record(surface);
        Assert.NotEmpty(dark.Commands);
        Assert.NotEqual(Fills(light).First(), Fills(dark).First());
    }

    /// <summary>A scoped token and local patch override the registered composite recipe.</summary>
    [Fact]
    public void CompositeStylePrecedenceAndTokens()
    {
        UiTheme theme = ModernThemes.Light.With(ModernThemes.Radius, 9f);
        UiStyle scoped = new UiStyle().With(ControlSurfaceStyle.ExpanderKey, new ControlSurfaceStyle { Background = SRgba<float>.Red });
        using var surface = new UiSurface(Theme(theme)[Style(scoped)[
            Expander(style: new ControlSurfaceStyle { CornerRadius = 2 })[
                Expander.Header()[Rectangle(width: 160, height: 32)]]]]);
        surface.SetViewport(new(200, 60));
        surface.UpdateLayout();
        FillRoundedRectCommand2D fill = Record(surface).Commands.OfType<FillRoundedRectCommand2D>().First();
        Assert.Equal(2, fill.Radius);
        Assert.Equal(SRgba<float>.Red, Assert.IsType<SolidPaintNode2D>(fill.Paint.Root).Color);
    }

    /// <summary>Missing tokens abort adoption and preserve the accepted element.</summary>
    [Fact]
    public void MissingCompositeTokenDoesNotReplaceElement()
    {
        var token = new ThemeToken<float>("Composite.Radius");
        Widget Build(UiTheme theme) => Theme(theme)[Expander(style: new ControlSurfaceStyle { CornerRadiusToken = token })];
        using var surface = new UiSurface(Build(ModernThemes.Light.With(token, 5f)));
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        UiElement original = surface.RootElement;
        surface.Rebuild(Build(ModernThemes.Light));
        Assert.Throws<InvalidOperationException>(surface.UpdateLayout);
        Assert.Same(original, surface.RootElement);
        surface.Rebuild(Build(ModernThemes.Light.With(token, 5f)));
        surface.UpdateLayout();
        Assert.NotEmpty(Record(surface).Commands);
    }

    /// <summary>Legacy standard themes keep previously transparent composite surfaces transparent.</summary>
    [Fact]
    public void StandardThemeRetainsTransparentSurface()
    {
        using var surface = new UiSurface(Theme(StandardThemes.Light)[Expander()]);
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        Assert.Empty(Record(surface).Commands);
    }

    /// <summary>A selected tab paints only its header, not its retained panel or sibling headers.</summary>
    [Fact]
    public void SelectedTabBackgroundStaysInHeader()
    {
        using var surface = new UiSurface(Theme(ModernThemes.Light)[Create("tabs")]);
        surface.SetViewport(new(260, 120));
        surface.UpdateLayout();
        FillRoundedRectCommand2D selected = Record(surface).Commands.OfType<FillRoundedRectCommand2D>()
            .First(command => Assert.IsType<SolidPaintNode2D>(command.Paint.Root).Color == new ThemeResolver(ModernThemes.Light).Resolve(ModernThemes.Selection));
        Assert.Equal(100, selected.Rect.Width);
        Assert.Equal(32, selected.Rect.Height);
    }

    /// <summary>Hovering panel content does not highlight an unrelated header.</summary>
    [Fact]
    public void HeaderHoverDoesNotFollowContent()
    {
        using var surface = new UiSurface(Theme(ModernThemes.Light)[Create("expander")]);
        surface.SetViewport(new(260, 120));
        surface.UpdateLayout();
        SRgba<float> normal = Fills(Record(surface)).First();
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(10, 10)));
        Assert.NotEqual(normal, Fills(Record(surface)).First());
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(10, 50)));
        Assert.Equal(normal, Fills(Record(surface)).First());
    }

    /// <summary>Header hover clears even when a child editor consumes the pointer move.</summary>
    /// <param name="tabs">Whether to exercise a TabItem instead of an Expander.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HeaderHoverClearsOverInteractiveContent(bool tabs)
    {
        Widget editor = TextBox(width: 240, height: 48);
        Widget declaration = tabs
            ? TabView(selectedKey: "one", headerWidth: 240, headerHeight: 32)[
                TabItem(key: "one")[TabItem.Header()[Rectangle(width: 240, height: 32)], TabItem.Content()[editor]]]
            : Expander(isExpanded: true)[
                Expander.Header()[Rectangle(width: 240, height: 32)], Expander.Content()[editor]];
        using var surface = new UiSurface(Theme(ModernThemes.Light)[declaration]);
        surface.SetViewport(new(260, 120));
        surface.UpdateLayout();
        SRgba<float> hover = new ThemeResolver(ModernThemes.Light).Resolve(ModernThemes.Hover);
        Assert.DoesNotContain(hover, Fills(Record(surface)));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(10, 10)));
        Assert.Contains(hover, Fills(Record(surface)));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(10, 50)));
        Assert.DoesNotContain(hover, Fills(Record(surface)));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(10, 10)));
        Assert.Contains(hover, Fills(Record(surface)));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Cancel, new(10, 10)));
        Assert.DoesNotContain(hover, Fills(Record(surface)));
    }

    /// <summary>Exports actual new composite surface recordings for both palettes.</summary>
    [Fact]
    public void ExportCompositeOverview()
    {
        var svg = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='1320' height='1000'><rect width='1320' height='1000' fill='#e8edf1'/>");
        ModernThemeTests.Label(svg, 40, 48, "LUMYTE / COMPOSITE CONTROLS", "#172b36", 25);
        ModernThemeTests.Label(svg, 40, 77, "Actual CPU drawings · new theme-aware surfaces · labels are annotations", "#566b78", 14);
        string[] kinds = ["expander", "tabs", "menu", "dialog", "toast"];
        string[] titles = ["Expander / expanded", "TabView + TabItem / selected", "Menu / items", "DialogContent / card", "Toast / notification"];
        for (int palette = 0; palette < 2; palette++)
        {
            UiTheme theme = palette == 0 ? ModernThemes.Light : ModernThemes.Dark;
            float x = 30 + (palette * 650);
            string ink = ModernThemeTests.Css(theme.Colors.OnSurface);
            svg.Append(CultureInfo.InvariantCulture, $"<rect x='{x}' y='105' width='630' height='865' rx='20' fill='{ModernThemeTests.Css(theme.Colors.Surface)}'/>");
            ModernThemeTests.Label(svg, x + 28, 149, palette == 0 ? "01 / LIGHT" : "02 / DARK", ink, 22);
            for (int row = 0; row < kinds.Length; row++)
            {
                float y = 205 + (row * 140);
                ModernThemeTests.Label(svg, x + 28, y + 22, titles[row], ink, 14);
                using var surface = new UiSurface(Theme(theme)[Stack()[Create(kinds[row])]]);
                surface.SetViewport(new(260, 100));
                surface.UpdateLayout();
                svg.Append(CultureInfo.InvariantCulture, $"<g transform='translate({x + 335} {y})'>");
                ModernThemeTests.AppendDrawing(svg, Record(surface));
                svg.Append("</g>");
                string caption = kinds[row] switch
                {
                    "expander" => "Display settings",
                    "tabs" => "General",
                    "menu" => "Open project",
                    "dialog" => "Project settings",
                    _ => "Changes saved",
                };
                ModernThemeTests.Label(svg, x + 347, y + 22, caption, ink, 13);
                if (kinds[row] == "tabs")
                {
                    ModernThemeTests.Label(svg, x + 347, y + 54, "Advanced", ink, 13);
                }
                else if (kinds[row] == "menu")
                {
                    ModernThemeTests.Label(svg, x + 347, y + 54, "Preferences", ink, 13);
                }
            }

            ModernThemeTests.Label(svg, x + 28, 938, "Theme → scope → direct style · token-driven 4px corners", ink, 13);
        }

        svg.Append("</svg>");
        string? directory = Environment.GetEnvironmentVariable("LUMYTE_THEME_CAPTURE");
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "modern-composites.svg"), svg.ToString());
        }
    }

    internal static Widget Create(string kind) => kind switch
    {
        "expander" => Expander(isExpanded: true)[
            Expander.Header()[Rectangle(width: 240, height: 32)],
            Expander.Content()[Rectangle(width: 240, height: 48)]],
        "tabs" => TabView(selectedKey: "one", headerWidth: 100, headerHeight: 32)[
            TabItem(key: "one")[TabItem.Header()[Rectangle(width: 100, height: 32)], TabItem.Content()[Rectangle(width: 140, height: 64)]],
            TabItem(key: "two")[TabItem.Header()[Rectangle(width: 100, height: 32)]]],
        "menu" => Menu()[MenuItem(key: "one")[Rectangle(width: 240, height: 32)], MenuItem(key: "two")[Rectangle(width: 240, height: 32)]],
        "dialog" => DialogContent()[DialogContent.Header()[Rectangle(width: 240, height: 32)], DialogContent.Content()[Rectangle(width: 240, height: 48)]],
        "toast" => Toast()[Toast.Header()[Rectangle(width: 240, height: 32)], Toast.Content()[Rectangle(width: 240, height: 24)]],
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    internal static DrawList2D Record(UiSurface surface)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        return canvas.End();
    }

    private static IEnumerable<SRgba<float>> Fills(DrawList2D drawing) => drawing.Commands.OfType<FillRoundedRectCommand2D>()
        .Select(command => Assert.IsType<SolidPaintNode2D>(command.Paint.Root).Color);
}
