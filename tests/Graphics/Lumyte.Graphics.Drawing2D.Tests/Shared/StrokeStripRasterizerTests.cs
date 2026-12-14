using System.Numerics;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Validates coverage counts and vertical coalescing independently of GPU rasterization.</summary>
public sealed partial class StrokeStripRasterizerTests
{
    private static Vector4[] Rectangle(float x, float y, float width, float height)
        => [new(x, y, 0, 0), new(x + width, y, 0, 0), new(x + width, y + height, 0, 0), new(x, y, 0, 0), new(x + width, y + height, 0, 0), new(x, y + height, 0, 0)];
}
