using System.Numerics;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks conservative spatial indexing without allocating coverage images.</summary>
public sealed partial class StrokeRegionIndexTests
{
    /// <summary>Disjoint regions retain disk coverage under shear and fractional translation.</summary>
    [Fact]
    public void AnalyticDiskCoverageSurvivesShearAndTranslation()
    {
        Vector4[] disk = [new(64, -64, 0, 0), new(12, 0, 0, 0), Vector4.Zero];
        var linear = new Matrix3x2(1.5f, 0.2f, -0.7f, 2, 0, 0);
        StrokeRegionIndex2D.Region[] regions = StrokeRegionIndex2D.Build(disk, linear, true);
        foreach (float fraction in new[] { 0f, 0.25f, 0.9999f })
        {
            for (int angle = 0; angle < 360; angle++)
            {
                float radians = angle * MathF.PI / 180;
                Vector2 point = Vector2.Transform(new Vector2(64, -64) + (new Vector2(MathF.Cos(radians), MathF.Sin(radians)) * 12), linear) + new Vector2(fraction);
                StrokeRegionIndex2D.Region region = Assert.Single(regions, region => point.X >= region.X && point.X < region.X + region.Size && point.Y >= region.Y && point.Y < region.Y + region.Size);
                Assert.Contains(0, region.Primitives);
            }
        }
    }

    /// <summary>Large primitives adapt cell size rather than allocating an unbounded tile index.</summary>
    [Fact]
    public void LongTrianglesRespectIndexBudget()
    {
        Vector4[] triangle = [new(-1000000, -1000000, 0, 0), new(1000000, -1000000, 0, 0), new(1000000, 1000000, 0, 0)];
        StrokeRegionIndex2D.Region[] regions = StrokeRegionIndex2D.Build(triangle, Matrix3x2.Identity, false);
        Assert.InRange(regions.Length, 1, 4096);
        Assert.True(regions[0].Size > 64);
        Assert.All(regions, region => Assert.Equal([0], region.Primitives));
        Assert.Empty(StrokeRegionIndex2D.Build([], Matrix3x2.Identity, false));
    }
}
