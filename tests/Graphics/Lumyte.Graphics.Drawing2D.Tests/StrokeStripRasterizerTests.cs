using System.Numerics;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Validates coverage counts and vertical coalescing independently of GPU rasterization.</summary>
public sealed class StrokeStripRasterizerTests
{
    /// <summary>Overlapping copies paint once and a large rectangle becomes one output rectangle.</summary>
    [Fact]
    public void RepeatedTrianglesMergeIntoOneRectangle()
    {
        Vector4[] rectangle = Rectangle(0, 0, 2000, 1200);
        Vector4[] triangles = [.. rectangle, .. rectangle, .. rectangle];
        var output = new List<Vector4>();
        Vector4 color = new(0, 0.5f, 0, 0.5f);
        StrokeStripRasterizer2D.Emit(triangles, Matrix3x2.Identity, new(0, 0, 2000, 1200), new(NormalizedClipKind2D.None, default, default, []), color, output);
        Assert.Equal([new Vector4(0, 0, 2000, 1200), color], output);
    }

    /// <summary>Fractional coverage is retained and empty rows never join separated rectangles.</summary>
    [Fact]
    public void PartialCoverageAndEmptyRowsArePreserved()
    {
        Vector4[] triangles = [.. Rectangle(0.25f, 0, 1.5f, 1), .. Rectangle(0.25f, 3, 1.5f, 1)];
        var output = new List<Vector4>();
        Vector4 color = new(0.5f);
        StrokeStripRasterizer2D.Emit(triangles, Matrix3x2.Identity, new(0, 0, 2, 4), new(NormalizedClipKind2D.None, default, default, []), color, output);
        Assert.Equal([new Vector4(0, 0, 2, 1), color * 0.75f, new Vector4(0, 3, 2, 1), color * 0.75f], output);
    }

    /// <summary>A pooled workspace clears prior coverage when a later shape touches different rows.</summary>
    [Fact]
    public void WorkspaceReuseDoesNotRetainCoverage()
    {
        var workspace = new StrokeStripWorkspace2D();
        var output = new List<Vector4>();
        Vector4 color = Vector4.One;
        NormalizedClip2D clip = new(NormalizedClipKind2D.None, default, default, []);
        StrokeStripRasterizer2D.Emit(Rectangle(0, 0, 10, 10), Matrix3x2.Identity, new(0, 0, 10, 10), clip, color, output, workspace);
        output.Clear();
        StrokeStripRasterizer2D.Emit(Rectangle(1, 7, 2, 1), Matrix3x2.Identity, new(0, 0, 4, 8), clip, color, output, workspace);
        Assert.Equal([new Vector4(1, 7, 2, 1), color], output);
        output.Clear();
        StrokeStripRasterizer2D.Emit(Rectangle(0.25f, 0, 1.5f, 1), Matrix3x2.Identity, new(0, 0, 2, 1), clip, color, output, workspace);
        Assert.Equal([new Vector4(0, 0, 2, 1), color * 0.75f], output);
    }

    private static Vector4[] Rectangle(float x, float y, float width, float height)
        => [new(x, y, 0, 0), new(x + width, y, 0, 0), new(x + width, y + height, 0, 0), new(x, y, 0, 0), new(x + width, y + height, 0, 0), new(x, y + height, 0, 0)];
}
