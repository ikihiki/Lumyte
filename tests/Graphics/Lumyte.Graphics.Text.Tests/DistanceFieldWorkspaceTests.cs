using Season.MSDF;
using Xunit;
using ManagedGenerator = Lumyte.Graphics.Text.DistanceFields.Managed.MsdfGenerator;
using MsdfRange = Season.MSDF.Range;

namespace Lumyte.Graphics.Text.Tests;

/// <summary>Compares reusable distance-query workspaces with the unmodified managed dependency.</summary>
public sealed class DistanceFieldWorkspaceTests
{
    /// <summary>Holes, overlaps, curve segments and reversed contours retain exactly the same distance samples.</summary>
    /// <param name="shapeKind">The contour fixture.</param>
    /// <param name="trueDistance">Whether alpha contains true distance.</param>
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    [InlineData(5, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    [InlineData(5, false)]
    public void WorkspacePreservesReferenceSamples(int shapeKind, bool trueDistance)
    {
        Shape shape = CreateShape(shapeKind);
        Bitmap expected = Render(shape, trueDistance, false);
        Bitmap actual = Render(shape, trueDistance, true);
        Assert.Equal(expected.GetRawData(), actual.GetRawData());
    }

    /// <summary>Error correction respects section offsets, padded row strides and both image orientations.</summary>
    /// <param name="trueDistance">Whether the image has an alpha distance channel.</param>
    /// <param name="downward">Whether the initial storage orientation points down.</param>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void SubsectionPreservesPixelsOutsideItsBounds(bool trueDistance, bool downward)
    {
        Shape shape = CreateShape(1);
        YAxisOrientation orientation = downward ? YAxisOrientation.Y_DOWNWARD : YAxisOrientation.Y_UPWARD;
        var expected = new Bitmap(82, 76, trueDistance ? 4 : 3, orientation);
        var actual = new Bitmap(82, 76, trueDistance ? 4 : 3, orientation);
        Array.Fill(expected.GetRawData(), -123f);
        Array.Fill(actual.GetRawData(), -123f);
        if (trueDistance)
        {
            Msdfgen.GenerateMTSDF(expected.GetSection(3, 4, 75, 68), shape, Projection(), new MsdfRange(8), new());
        }
        else
        {
            Msdfgen.GenerateMSDF(expected.GetSection(3, 4, 75, 68), shape, Projection(), new MsdfRange(8), new());
        }

        ManagedGenerator.Generate(actual.GetSection(3, 4, 75, 68), shape, Projection(), new MsdfRange(8), new(), trueDistance);
        Assert.Equal(expected.GetRawData(), actual.GetRawData());
        Assert.Equal(-123f, actual.GetRawData()[0]);
        Assert.Equal(-123f, actual.GetRawData()[^1]);
    }

    /// <summary>Independent invocations never share mutable selector or error-correction state.</summary>
    /// <returns>Completion after concurrent generations are compared.</returns>
    [Fact]
    public async Task ParallelInvocationsPreserveReferenceSamplesAsync()
    {
        float[][] expected = Enumerable.Range(0, 6).Select(kind => Render(CreateShape(kind), true, false).GetRawData()).ToArray();
        Task[] tasks = Enumerable.Range(0, 12).Select(index => Task.Run(() =>
        {
            int kind = index % expected.Length;
            Assert.Equal(expected[kind], Render(CreateShape(kind), true, true).GetRawData());
        })).ToArray();
        await Task.WhenAll(tasks);
    }

    /// <summary>A cancelled generation does not publish or poison the next use of the output storage.</summary>
    [Fact]
    public void CancelledInvocationLeavesSubsequentGenerationUsable()
    {
        Shape shape = CreateShape(1);
        var output = new Bitmap(72, 64, 4, YAxisOrientation.Y_DOWNWARD);
        Array.Fill(output.GetRawData(), -123f);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => ManagedGenerator.Generate(output.Section(), shape, Projection(), new MsdfRange(8), new(), true, cancellation.Token));
        Assert.All(output.GetRawData(), value => Assert.Equal(-123f, value));
        ManagedGenerator.Generate(output.Section(), shape, Projection(), new MsdfRange(8), new(), true);
        Assert.Equal(Render(shape, true, false).GetRawData(), output.GetRawData());
    }

    /// <summary>Pixel queries no longer allocate selector graphs, polynomial arrays or interpolation arrays.</summary>
    [Fact]
    public void ReuseRemovesMostGenerationAllocations()
    {
        Shape shape = CreateShape(1);
        _ = Render(shape, true, false);
        _ = Render(shape, true, true);
        long before = GC.GetAllocatedBytesForCurrentThread();
        _ = Render(shape, true, false);
        long referenceBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread();
        _ = Render(shape, true, true);
        long workspaceBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(workspaceBytes * 4 < referenceBytes, $"Workspace allocated {workspaceBytes} bytes; reference allocated {referenceBytes} bytes.");
    }

    private static Projection Projection() => new(new Vector2(1, 1), new Vector2(8, 8));

    private static Bitmap Render(Shape shape, bool trueDistance, bool optimized)
    {
        var output = new Bitmap(72, 64, trueDistance ? 4 : 3, YAxisOrientation.Y_DOWNWARD);
        var config = new MSDFGeneratorConfig();
        if (optimized)
        {
            ManagedGenerator.Generate(output.Section(), shape, Projection(), new MsdfRange(8), config, trueDistance);
        }
        else if (trueDistance)
        {
            Msdfgen.GenerateMTSDF(output.Section(), shape, Projection(), new MsdfRange(8), config);
        }
        else
        {
            Msdfgen.GenerateMSDF(output.Section(), shape, Projection(), new MsdfRange(8), config);
        }

        return output;
    }

    private static Shape CreateShape(int kind)
    {
        var shape = new Shape();
        if (kind is 1 or 2)
        {
            Contour contour = shape.AddContour();
            if (kind == 1)
            {
                contour.AddEdge(new EdgeHolder(new Vector2(16, 0), new Vector2(32, 0), new Vector2(32, 16)));
                contour.AddEdge(new EdgeHolder(new Vector2(32, 16), new Vector2(32, 32), new Vector2(16, 32)));
                contour.AddEdge(new EdgeHolder(new Vector2(16, 32), new Vector2(0, 32), new Vector2(0, 16)));
                contour.AddEdge(new EdgeHolder(new Vector2(0, 16), new Vector2(0, 0), new Vector2(16, 0)));
            }
            else
            {
                contour.AddEdge(new EdgeHolder(new Vector2(16, 0), new Vector2(25, 0), new Vector2(32, 7), new Vector2(32, 16)));
                contour.AddEdge(new EdgeHolder(new Vector2(32, 16), new Vector2(32, 25), new Vector2(25, 32), new Vector2(16, 32)));
                contour.AddEdge(new EdgeHolder(new Vector2(16, 32), new Vector2(7, 32), new Vector2(0, 25), new Vector2(0, 16)));
                contour.AddEdge(new EdgeHolder(new Vector2(0, 16), new Vector2(0, 7), new Vector2(7, 0), new Vector2(16, 0)));
            }

            Polygon(shape, [new(10, 10), new(10, 22), new(22, 22), new(22, 10)]);
        }
        else if (kind == 3)
        {
            Polygon(shape, [new(0, 0), new(32, 0), new(32, 32), new(0, 32)]);
            Polygon(shape, [new(16, 8), new(48, 8), new(48, 40), new(16, 40)]);
        }
        else if (kind == 4)
        {
            Polygon(shape, [new(-2.25, 1.5), new(32, 32), new(0, 32), new(32, 0)]);
        }
        else
        {
            Polygon(shape, [new(0, 0), new(32, 0), new(32, 32), new(0, 32)]);
            Polygon(shape, [new(10, 10), new(10, 22), new(22, 22), new(22, 10)]);
            if (kind == 5)
            {
                foreach (Contour contour in shape.Contours)
                {
                    contour.Reverse();
                }
            }
        }

        shape.Normalize();
        EdgeColoring.EdgeColoringInkTrap(shape, 3, 0);
        return shape;
    }

    private static void Polygon(Shape shape, Vector2[] points)
    {
        Contour contour = shape.AddContour();
        for (int i = 0; i < points.Length; i++)
        {
            contour.AddEdge(new EdgeHolder(points[i], points[(i + 1) % points.Length]));
        }
    }
}
