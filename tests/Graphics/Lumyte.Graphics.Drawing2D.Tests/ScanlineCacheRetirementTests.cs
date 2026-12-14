using System.Numerics;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks that partial retirement preserves edge and row address relationships.</summary>
public sealed class ScanlineCacheRetirementTests
{
    /// <summary>Recent geometry and cached rows remain usable after GPU data compaction.</summary>
    [Fact]
    public void CompactionRemapsRowsAndKeepsRecentEntry()
    {
        var cache = new ScanlineGeometryCache2D(vectorLimit: 10);
        var scratch = new List<uint>();
        Path2D[] paths = [Box(0), Box(20), Box(40)];
        ScanlineGeometryCache2D.Entry? last = null;
        foreach (Path2D path in paths)
        {
            last = cache.Get(path, Matrix3x2.Identity);
            _ = last.Edges;
            Assert.NotNull(cache.GetRow(last, 5, 0, scratch));
        }

        Assert.True(cache.BeginFrame());
        Assert.True(cache.Evictions > 0);
        Assert.Equal(1, cache.Compactions);
        Assert.Same(last, cache.Get(paths[^1], Matrix3x2.Identity));
        ScanlineGeometryCache2D.Row row = cache.GetRow(last!, 5, 0, scratch)!.Value;
        scratch.Clear();
        last!.Candidates(3.99f, 6.01f, 0, scratch);
        uint[] expected = scratch.ToArray();
        uint[] actual = new uint[row.Count];
        for (int index = 0; index < actual.Length; index++)
        {
            Vector4 vector = cache.Data[(row.First + index) / 4];
            float value = (index % 4) switch { 0 => vector.X, 1 => vector.Y, 2 => vector.Z, _ => vector.W };
            actual[index] = BitConverter.SingleToUInt32Bits(value);
            Assert.InRange(actual[index], (uint)last.First, (uint)(last.First + last.Edges.Length - 1));
        }

        Assert.Equal(expected, actual);
        Assert.Equal(1, cache.RowHits);
        Assert.NotSame(last, cache.Get(paths[0], Matrix3x2.Identity));
    }

    /// <summary>Experimental task templates are rebuilt against relocated rows.</summary>
    [Fact]
    public void CompactionInvalidatesBlockTemplatesWithoutDiscardingRows()
    {
        var cache = new ScanlineGeometryCache2D(vectorLimit: 60);
        var scratch = new List<uint>();
        ScanlineGeometryCache2D.Entry? last = null;
        foreach (float x in new float[] { 0, 20, 40 })
        {
            last = cache.Get(Box(x), Matrix3x2.Identity);
            Assert.NotNull(cache.GetBlock(last, 0, scratch));
        }

        Assert.True(cache.BeginFrame());
        Assert.NotEmpty(last!.Rows);
        Assert.Empty(last.Blocks);
        ScanlineGeometryCache2D.RowBlock block = cache.GetBlock(last, 0, scratch)!;
        foreach (ScanlineGeometryCache2D.RowGroup? group in block.Groups)
        {
            if (group is null)
            {
                continue;
            }

            for (int index = 0; index < group.Ys.Length; index++)
            {
                Vector4 task = cache.Data[group.First + index];
                int first = BitConverter.SingleToInt32Bits(task.Z) & int.MaxValue;
                Assert.Equal(last.Rows[group.Ys[index]].First, first);
            }
        }

        Assert.True(cache.RowHits > 0);
        Assert.Equal(0, cache.RowBuilds);
        Assert.Equal(1, cache.PlanBuilds);
    }

    /// <summary>Visible shapes take priority over newer shapes from an incompatible view.</summary>
    [Fact]
    public void ActiveViewRetainsNeededRowsInsteadOfUnusedRecentShapes()
    {
        var cache = new ScanlineGeometryCache2D(vectorLimit: 10);
        Path2D[] paths = [Box(0), Box(20), Box(40)];
        var entries = new List<ScanlineGeometryCache2D.Entry>();
        foreach (Path2D path in paths)
        {
            ScanlineGeometryCache2D.Entry entry = cache.Get(path, Matrix3x2.Identity);
            entries.Add(entry);
            cache.GetRow(entry, 5, 0, []);
        }

        Assert.True(cache.BeginFrame(new HashSet<(Path2D, Matrix3x2)> { (paths[1], Matrix3x2.Identity) }));
        Assert.Same(entries[1], cache.Get(paths[1], Matrix3x2.Identity));
        Assert.Equal(2, cache.Evictions);
        Assert.Equal(0, entries[1].First);
        Assert.NotNull(cache.GetRow(entries[1], 5, 0, []));
        Assert.Equal(0, cache.RowBuilds);
    }

    /// <summary>Repeated translated queries preserve edge indices while skipping horizontal edges.</summary>
    /// <param name="height">Zero for horizontal edges only or a positive height for closed boxes.</param>
    [Theory]
    [InlineData(0f)]
    [InlineData(4.5f)]
    public void CachedCandidateIndexMatchesDirectIntervals(float height)
    {
        var builder = new PathBuilder2D();
        for (int i = 0; i < 12; i++)
        {
            builder.MoveTo(new(0, i));
            builder.LineTo(new(4, i));
            builder.LineTo(new(4, i + height));
            builder.LineTo(new(0, i + height));
            builder.Close();
        }

        var cache = new ScanlineGeometryCache2D();
        _ = cache.Get(Box(10), Matrix3x2.Identity).Edges;
        ScanlineGeometryCache2D.Entry entry = cache.Get(builder.Build(), Matrix3x2.Identity);
        var actual = new List<uint>();
        foreach (float shift in new[] { 0f, -2.5f, 0.125f })
        {
            for (int row = -3; row <= 16; row++)
            {
                actual.Clear();
                entry.Candidates(row, row + 1, shift, actual);
                actual.Sort();
                var expected = new List<uint>();
                for (int i = 0; i < entry.Edges.Length; i++)
                {
                    Vector4 edge = entry.Edges[i];
                    float a = edge.Y + shift, b = edge.W + shift;
                    if (a != b && MathF.Max(a, b) > row && MathF.Min(a, b) < row + 1)
                    {
                        expected.Add((uint)(entry.First + i));
                    }
                }

                Assert.Equal(expected, actual);
            }
        }
    }

    private static Path2D Box(float x)
    {
        var builder = new PathBuilder2D();
        builder.MoveTo(new(x, 0));
        builder.LineTo(new(x + 10, 0));
        builder.LineTo(new(x + 10, 10));
        builder.LineTo(new(x, 10));
        builder.Close();
        return builder.Build();
    }
}
