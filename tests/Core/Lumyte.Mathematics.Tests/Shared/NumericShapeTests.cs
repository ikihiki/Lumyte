using System.Numerics;
using Lumyte.Mathematics.Geometry;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Verifies generalized shape storage, exact predicates and checked boundaries.</summary>
public sealed partial class NumericShapeTests
{
    private static void Check<T>()
        where T : INumber<T>
    {
        T zero = T.Zero;
        T one = T.One;
        T two = T.CreateChecked(2);
        T three = T.CreateChecked(3);
        T four = T.CreateChecked(4);
        T five = T.CreateChecked(5);
        var point = new Point2D<T>(three, four);
        var circle = new Circle2D<T>(default, five);
        Assert.True(circle.Contains(point));
        Assert.False(new Circle2D<T>(default, four).Contains(point));
        Assert.True(new Sphere3D<T>(default, five).Contains(new(zero, three, four)));
        Assert.True(new Ellipse2D<T>(default, five, five).Contains(point));
        Assert.False(new Ellipse2D<T>(default, three, four).Contains(point));
        Assert.True(new Ellipse2D<T>(default, zero, four).Contains(new(zero, four)));
        var rect = new Rect2D<T>(zero, zero, four, four);
        Assert.True(rect.Contains(new(four, four)));
        Assert.False(rect.ContainsHalfOpen(new(four, four)));
        Assert.True(rect.ContainsHalfOpen(default));
        Assert.Equal(rect, Rect2D<T>.FromMinMax(default, new(four, four)));
        Assert.Equal(rect, Rect2D<T>.FromPoints([new(four, zero), new(zero, four)]));
        Assert.True(Rect2D<T>.TryFromPoints([new(four, zero), new(zero, four)], out Rect2D<T> pointBounds));
        Assert.Equal(rect, pointBounds);
        Assert.Equal(rect, Rect2D<T>.FromCenterSize(new(two, two), four, four));
        Assert.True(Rect2D<T>.TryCreate(zero, zero, four, four, out Rect2D<T> created));
        Assert.Equal(rect, created);
        Assert.Equal(rect, rect.Offset(one, one).OffsetInverse(one, one));
        Assert.Equal(rect, rect.ConvertChecked<T>());
        Assert.True(Circle2D<T>.TryCreate(default, five, out _));
        Assert.True(Sphere3D<T>.TryCreate(default, five, out _));
        Assert.True(Ellipse2D<T>.TryCreate(default, five, four, out _));
        Assert.True(RoundedRect2D<T>.TryCreate(rect, two, out RoundedRect2D<T> rounded));
        Assert.True(rounded.Contains(new(zero, two)));
        Assert.False(rounded.Contains(default));
        Assert.Equal(two, rounded.Radius);
        Assert.Equal(circle, circle.ConvertChecked<T>());
        Assert.Equal(rounded, rounded.ConvertChecked<T>());
        Assert.Equal(new Ellipse2D<T>(default, five, four), new Ellipse2D<T>(default, five, four).ConvertChecked<T>());
        Assert.Equal(new Sphere3D<T>(default, five), new Sphere3D<T>(default, five).ConvertChecked<T>());
        var box = AxisAlignedBox3D<T>.FromCenterSize(new(two, two, two), four, four, four);
        Assert.True(box.Contains(new(four, four, four)));
        Assert.Equal(box, AxisAlignedBox3D<T>.FromPoints([new(four, zero, four), new(zero, four, zero)]));
        Assert.True(AxisAlignedBox3D<T>.TryFromPoints([new(four, zero, four), new(zero, four, zero)], out AxisAlignedBox3D<T> pointBox));
        Assert.Equal(box, pointBox);
        Assert.True(box.TryIntersect(default, out _));
        Assert.Equal(box, box.ConvertChecked<T>());
        Assert.Equal(box, box.Union(default));
        Assert.False(box.TryIntersect(new(new(five, five, five), new(five, five, five)), out _));
        Assert.True(Bounds2D<T>.Empty.IsEmpty);
        Assert.Equal(new Bounds2D<T>(zero, zero, four, four), Bounds2D<T>.FromCenterSize(new(two, two), four, four));
        Assert.True(Bounds2D<T>.TryCreate(zero, zero, four, four, out Bounds2D<T> raw));
        Assert.Equal(raw, raw.ConvertChecked<T>());
        Assert.True(new Bounds2D<T>(zero, zero, four, four).Contains(one, one));
        Assert.True(default(Rect2D<T>).IsEmpty);
        Assert.True(default(Rect2D<T>).Contains(default));
        Assert.False(default(Rect2D<T>).ContainsHalfOpen(default));
        Assert.True(default(Circle2D<T>).Contains(default));
        Assert.True(default(Sphere3D<T>).Contains(default));
        Assert.True(default(Ellipse2D<T>).Contains(default));
        Assert.True(default(RoundedRect2D<T>).Contains(default));
    }
}
