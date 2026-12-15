using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks unit-opacity lowering without changing public graphs or borrowed image inputs.</summary>
public sealed partial class UnitOpacityTests
{
    private static DrawingTargetInfo2D Target() => new()
    {
        Description = new() { Width = 64, Height = 64, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment },
    };
}
