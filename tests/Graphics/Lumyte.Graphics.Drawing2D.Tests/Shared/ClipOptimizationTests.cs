using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Bit-exact differential tests against the preserved pre-optimization rasterizer.</summary>
public sealed partial class ClipOptimizationTests
{
    private static DrawingTargetInfo2D Target() => new()
    {
        Description = new() { Width = 12, Height = 12, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment },
    };
}
