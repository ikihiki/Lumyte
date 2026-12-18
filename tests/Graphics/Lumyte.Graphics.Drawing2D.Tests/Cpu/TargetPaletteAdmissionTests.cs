using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks palette admission in target descriptors without creating a graphics device.</summary>
public sealed class TargetPaletteAdmissionTests
{
    /// <summary>Checks target descriptors preserve palette values and reject invalid replacements.</summary>
    [Fact]
    public void TargetsPreservePaletteValues()
    {
        SRgba<float> color = SRgba<float>.CornflowerBlue;
        var target = new RenderTarget2D { View = null!, ClearColor = color };
        var info = new DrawingTargetInfo2D { Description = null!, ClearColor = color };
        var binding = new RenderTargetBinding2D { Description = null!, Texture = null!, ClearColor = color };
        Assert.Equal(color, target.ClearColor);
        Assert.Equal(color, info.ClearColor);
        Assert.Equal(color, binding.ClearColor);
        var raw = new SRgba<float>(2, 0, 0, 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => target with { ClearColor = raw });
        Assert.Equal(color, target.ClearColor);
    }
}
