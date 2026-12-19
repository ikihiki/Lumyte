using Lumyte.Mathematics.Colors;
using Lumyte.UI.TextEditing;
using Xunit;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks semantic palette conversion at actual application, text and target admission boundaries.</summary>
public sealed partial class AutoPaletteAdmissionTests
{
    /// <summary>Precomputed normalized values satisfy the same unit checks without a drawing-specific bridge.</summary>
    [Fact]
    public void PaletteValuesEnterTargetsOptionsAndTextStylesDirectly()
    {
        SRgba<float> cornflower = SRgba<float>.CornflowerBlue;
        var options = new UiApplicationOptions { Background = SRgba<float>.White };
        Assert.Equal(new SRgba<float>(1, 1, 1, 1), options.Background);
        var style = new ImeCandidateStyle { Background = SRgba<float>.White, Foreground = SRgba<float>.Black, SelectedBackground = SRgba<float>.Blue, SelectedForeground = SRgba<float>.White };
        Assert.Equal(SRgba<float>.Blue, style.SelectedBackground);
        Assert.Equal(SRgba<float>.Black, style.Foreground);
        var raw = new SRgba<float>(2, 0, 0, 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => options with { Background = raw });
        Assert.Throws<ArgumentOutOfRangeException>(() => style with { Foreground = raw });
        Assert.Equal(SRgba<float>.Black, style.Foreground);
    }
}
