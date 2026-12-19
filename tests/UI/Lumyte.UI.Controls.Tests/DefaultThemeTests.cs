using Lumyte.Graphics.Drawing2D;
using Lumyte.UI.Styling;
using Xunit;

namespace Lumyte.UI.Controls.Tests;

/// <summary>Checks standard component defaults without depending on the aggregate UI library.</summary>
public sealed class DefaultThemeTests
{
    /// <summary>A bare Switch uses the shared standard recipe without a theme wrapper.</summary>
    [Fact]
    public void BareSwitchUsesStandardRecipe()
    {
        using var surface = new UiSurface(new Compose.Definitions.Switch { IsOn = true });
        surface.SetViewport(new(120, 40));
        surface.UpdateLayout();
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        DrawList2D drawing = canvas.End();
        Assert.True(drawing.Count > 0);
        SwitchStyle style = UiComponentStyleState<SwitchStyle>.Resolve(StandardThemes.Light, UiStyle.Empty);
        Assert.Equal(4, style.CornerRadius);
        Assert.Equal(36, style.MarkSize);
        Assert.Equal(10, style.Gap);
    }
}
