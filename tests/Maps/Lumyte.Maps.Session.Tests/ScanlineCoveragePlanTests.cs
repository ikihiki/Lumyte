using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Verifies that implicit tiles never replace a nonconstant sixteen-sample mask.</summary>
public sealed class ScanlineCoveragePlanTests
{
    /// <summary>Clips, holes, self intersections and almost-horizontal edges keep boundary samples explicit.</summary>
    [Fact]
    public void ImplicitTilesAgreeWithIndependentScalarSamples()
    {
        Vector4[] outer = Box(-4, -4, 77, 61);
        Vector4[][] cases =
        [
            outer,
            [.. outer, .. Box(16, 16, 48, 40)],
            [.. outer, .. Box(MathF.BitDecrement(16), 16, MathF.BitIncrement(48), 40).Select(edge => new Vector4(edge.Z, edge.W, edge.X, edge.Y))],
            [new(0, 0, 72, 56), new(72, 56, 0, 56), new(0, 56, 72, 0), new(72, 0, 0, 0)],
            [new(-2, 7.999999f, 76, 8.000001f), new(76, 8.000001f, 72, 53), new(72, 53, -2, 53), new(-2, 53, -2, 7.999999f)],
            [.. outer, .. Enumerable.Range(0, 9).SelectMany(index => Box((index * 8) + 0.125f, 1.375f, (index * 8) + 3.875f, 54.625f))],
            Box(-999999, -999999, 999999, 999999),
            Box(-1000001, -1000001, 1000001, 1000001),
        ];
        foreach (Vector4[] edges in cases)
        {
            foreach (FillRule2D rule in Enum.GetValues<FillRule2D>())
            {
                foreach (Vector2 shift in new[] { Vector2.Zero, new Vector2(0.375f, -0.625f) })
                {
                    foreach (Vector4 clip in new[] { new Vector4(0, 0, 73, 57), new Vector4(2.375f, 3.625f, 69.125f, 54.875f) })
                    {
                        var shape = new ScanlineCoveragePlan2D.Shape(3, new(0, 0, 73, 57), clip, edges, shift, rule);
                        var plan = ScanlineCoveragePlan2D.Build([shape]);
                        Assert.InRange(plan.Words, plan.Metadata.Length, 2 + 4 + (37 * 57));
                        for (int y = 0; y < 57; y++)
                        {
                            for (int x = 0; x < 73; x++)
                            {
                                uint location = Location(plan, shape.Index, x, y);
                                if (location == ScanlineCoveragePlan2D.Empty || location == ScanlineCoveragePlan2D.Full)
                                {
                                    Assert.Equal(location == ScanlineCoveragePlan2D.Full ? 0xffffu : 0u, Scalar(shape, x, y));
                                }
                                else
                                {
                                    Assert.InRange(location, (uint)plan.Metadata.Length, (uint)plan.Words - 1);
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    /// <summary>Odd widths and gaps in shape indices cannot assign two pixels from different shapes to one word.</summary>
    [Fact]
    public void PackedRowsHaveDisjointOwnersAndSparseConstantsNeedNoPixels()
    {
        ScanlineCoveragePlan2D.Shape[] shapes =
        [
            new(2, new(0, 0, 3, 5), new(0, 0, 3, 5), Box(0.125f, 0.375f, 2.875f, 4.625f), default, FillRule2D.NonZero),
            new(4, new(0, 0, 17, 9), new(0, 0, 17, 9), Box(0.125f, 0.375f, 16.875f, 8.625f), default, FillRule2D.NonZero),
            new(5, new(0, 0, 65, 33), new(0, 0, 65, 33), Box(-100, -100, 100, 100), default, FillRule2D.NonZero),
            new(6, new(0, 0, 65, 33), new(0, 0, 65, 33), [.. Box(-100, -100, 100, 100), .. Box(-100, -100, 100, 100)], default, FillRule2D.EvenOdd),
        ];
        var plan = ScanlineCoveragePlan2D.Build(shapes);
        Assert.True(plan.DenseShapes > 0 && plan.FullTiles > 0 && plan.EmptyTiles > 0);
        var words = new HashSet<uint>();
        foreach (ScanlineCoveragePlan2D.Shape shape in shapes)
        {
            for (int y = 0; y < shape.Bounds.W; y++)
            {
                for (int x = 0; x < shape.Bounds.Z; x += 2)
                {
                    uint location = Location(plan, shape.Index, x, y);
                    if (location < ScanlineCoveragePlan2D.Empty)
                    {
                        Assert.True(words.Add(location), $"Word {location} has two independent writers.");
                        if (x + 1 < shape.Bounds.Z)
                        {
                            Assert.Equal(location, Location(plan, shape.Index, x + 1, y));
                        }
                    }
                }
            }
        }

        var constants = ScanlineCoveragePlan2D.Build(shapes[2..]);
        Assert.False(constants.HasRasterData);
        Assert.Equal(constants.Metadata.Length, constants.Words);
    }

    /// <summary>Dense classification scratch cannot leak into later maps or an earlier retained plan.</summary>
    [Fact]
    public void MixedPlansKeepExactIndependentMetadata()
    {
        var full = new ScanlineCoveragePlan2D.Shape(2, new(0, 0, 16, 16), new(0, 0, 16, 16), Box(-4, -4, 20, 20), default, FillRule2D.NonZero);
        var dense = new ScanlineCoveragePlan2D.Shape(3, new(0, 0, 3, 5), new(0, 0, 3, 5), Box(0, 0, 3, 5), default, FillRule2D.NonZero);
        ScanlineCoveragePlan2D.Shape empty = full with { Index = 5, Edges = [] };
        var first = ScanlineCoveragePlan2D.Build([full, dense, empty]);
        var second = ScanlineCoveragePlan2D.Build([empty with { Index = 2 }, dense, full with { Index = 5 }]);

        uint[] expected =
        [
            2, 4,
            1, 18, 2, 0,
            0, 26, 2, 0,
            0, 0, 0, 0,
            1, 22, 2, 0,
            uint.MaxValue, uint.MaxValue, uint.MaxValue, uint.MaxValue,
            ScanlineCoveragePlan2D.Empty, ScanlineCoveragePlan2D.Empty, ScanlineCoveragePlan2D.Empty, ScanlineCoveragePlan2D.Empty,
        ];
        Assert.Equal(expected, first.Metadata);
        Assert.Equal(36, first.Words);
        Assert.Equal(4, first.FullTiles);
        Assert.Equal(4, first.EmptyTiles);
        Assert.Equal(1, first.DenseShapes);
        Assert.Equal(ScanlineCoveragePlan2D.Empty, Location(second, 2, 0, 0));
        Assert.Equal(ScanlineCoveragePlan2D.Full, Location(second, 5, 15, 15));
    }

    private static uint Location(ScanlineCoveragePlan2D plan, int shape, int x, int y)
    {
        int header = 2 + ((shape - (int)plan.Metadata[0]) * 4);
        uint start = plan.Metadata[header + 1], pitch = plan.Metadata[header + 2];
        if (plan.Metadata[header] == 0)
        {
            return start + ((uint)y * pitch) + ((uint)x / 2);
        }

        uint tile = plan.Metadata[start + (((uint)y / 8) * pitch) + ((uint)x / 8)];
        return tile >= ScanlineCoveragePlan2D.Empty ? tile : tile + (((uint)y & 7) * 4) + (((uint)x & 7) / 2);
    }

    private static uint Scalar(ScanlineCoveragePlan2D.Shape shape, int x, int y)
    {
        uint mask = 0;
        for (int sy = 0; sy < 4; sy++)
        {
            float py = y + ((sy + 0.5f) / 4);
            for (int sx = 0; sx < 4; sx++)
            {
                float px = x + ((sx + 0.5f) / 4);
                if (px < shape.Clip.X || px >= shape.Clip.Z || py < shape.Clip.Y || py >= shape.Clip.W)
                {
                    continue;
                }

                int winding = 0;
                foreach (Vector4 raw in shape.Edges)
                {
                    Vector4 edge = raw + new Vector4(shape.Shift, shape.Shift.X, shape.Shift.Y);
                    if (((edge.Y <= py && edge.W > py) || (edge.W <= py && edge.Y > py)) && edge.X + ((py - edge.Y) * (edge.Z - edge.X) / (edge.W - edge.Y)) <= px)
                    {
                        winding += edge.W > edge.Y ? 1 : -1;
                    }
                }

                if (shape.Rule == FillRule2D.EvenOdd ? (winding & 1) != 0 : winding != 0)
                {
                    mask |= 1u << ((sy * 4) + sx);
                }
            }
        }

        return mask;
    }

    private static Vector4[] Box(float left, float top, float right, float bottom) => [new(left, top, right, top), new(right, top, right, bottom), new(right, bottom, left, bottom), new(left, bottom, left, top)];
}
