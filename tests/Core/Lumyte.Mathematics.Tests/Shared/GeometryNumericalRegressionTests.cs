using System.Numerics;
using Lumyte.Mathematics.Geometry;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Protects geometry predicates and projections across mixed numerical scales.</summary>
public sealed partial class GeometryNumericalRegressionTests
{
    private static void CheckUnderflowingProjection<T>(T large, T small)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        Assert.Equal(T.Zero, small / large);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            T direction = T.CreateChecked(sign);
            T projected = direction * small;
            T end = direction * large;
            var expected2D = new Point2D<T>(projected, T.Zero);
            Assert.Equal(expected2D, new Segment2D<T>(default, new(end, T.Zero)).ClosestPoint(expected2D));
            Assert.Equal(expected2D, new Segment2D<T>(default, new(end, T.Zero)).ClosestPoint(new(projected, large)));
            Assert.Equal(default, new Segment2D<T>(default, new(end, T.Zero)).ClosestPoint(new(-projected, large)));
            Assert.Equal(new Point2D<T>(end, T.Zero), new Segment2D<T>(default, new(end, T.Zero)).ClosestPoint(new(end, large)));
            for (int axis = 0; axis < 3; axis++)
            {
                Point3D<T> endpoint = axis == 0 ? new(end, T.Zero, T.Zero) : axis == 1 ? new(T.Zero, end, T.Zero) : new(T.Zero, T.Zero, end);
                Point3D<T> query = axis == 0 ? new(projected, large, T.Zero) : axis == 1 ? new(T.Zero, projected, large) : new(large, T.Zero, projected);
                Point3D<T> expected = axis == 0 ? new(projected, T.Zero, T.Zero) : axis == 1 ? new(T.Zero, projected, T.Zero) : new(T.Zero, T.Zero, projected);
                Assert.Equal(expected, new Segment3D<T>(default, endpoint).ClosestPoint(query));
            }
        }
    }
}
