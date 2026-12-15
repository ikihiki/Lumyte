using System.Numerics;
using Lumyte.Mathematics.Geometry;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Verifies immutable generic geometry, numerical limits, and degenerate closed sets.</summary>
public sealed partial class GeometryPrimitivesTests
{
    private static void CheckShapes<T>()
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        T zero = T.Zero;
        T one = T.One;
        T three = T.CreateChecked(3);
        T four = T.CreateChecked(4);
        T five = T.CreateChecked(5);
        var point = new Point2D<T>(three, four);
        Assert.Equal(five, point.DistanceTo(default));
        Assert.Equal(five, new Point3D<T>(zero, three, four).DistanceTo(default));
        Assert.True(new Circle2D<T>(default, five).Contains(point));
        Assert.False(new Circle2D<T>(default, four).Contains(point));
        Assert.True(new Sphere3D<T>(default, five).Contains(new Point3D<T>(zero, three, four)));
        var rect = new Rect2D<T>(zero, zero, three, four);
        Assert.True(rect.Contains(point));
        Assert.False(rect.ContainsHalfOpen(point));
        Assert.True(rect.ContainsHalfOpen(default));
        Assert.Equal(point, rect.Max);
        Assert.True(new Rect2D<T>(zero, zero, zero, four).Contains(new Point2D<T>(zero, one)));
        Assert.True(new AxisAlignedBox3D<T>(default, new Point3D<T>(one, three, four)).Contains(new Point3D<T>(one, three, four)));
        Assert.True(default(Circle2D<T>).Contains(default));
        Assert.True(default(Sphere3D<T>).Contains(default));
        Assert.True(default(Rect2D<T>).Contains(default));
        Assert.False(default(Rect2D<T>).ContainsHalfOpen(default));
        Assert.True(default(AxisAlignedBox3D<T>).Contains(default));
        Assert.True(default(RoundedRect2D<T>).Contains(default));
        Assert.True(default(Ellipse2D<T>).Contains(default));
        Assert.Equal(default, new Point2D<T>(-zero, zero));
        Assert.Equal(default(Point2D<T>).GetHashCode(), new Point2D<T>(-zero, zero).GetHashCode());
        T tolerance = T.CreateChecked(0.01);
        Assert.True(new Point2D<T>(three, zero).DistanceTo(new Segment2D<T>(default, new Point2D<T>(five, zero)).ClosestPoint(point)) <= tolerance);
        Assert.True(new Point3D<T>(zero, three, zero).DistanceTo(new Segment3D<T>(default, new Point3D<T>(zero, five, zero)).ClosestPoint(new Point3D<T>(one, three, one))) <= tolerance);
    }
}
