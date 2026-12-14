using System.Numerics;
using Lumyte.Mathematics.Geometry;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Regressions for PR128comment4552694976 and the downward IEEE clamp policy.</summary>
public sealed partial class ReviewRoundedSubnormalTests
{
    private static void CheckOddSubnormals<T>()
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        T unit = T.Epsilon;
        foreach (int multiple in new[] { 1, 3, 5, 7 })
        {
            T extent = T.CreateChecked(multiple) * unit;
            T tooLarge = T.CreateChecked((multiple + 1) / 2) * unit;
            foreach (Rect2D<T> bounds in new[]
            {
                new Rect2D<T>(T.Zero, T.Zero, extent, extent),
                new Rect2D<T>(T.Zero, T.Zero, extent, T.One),
                new Rect2D<T>(T.Zero, T.Zero, T.One, extent),
            })
            {
                T floorHalf = T.CreateChecked(multiple / 2) * unit;
                var clamped = new RoundedRect2D<T>(bounds, tooLarge);
                Assert.Equal(floorHalf, clamped.Radius);
                Assert.True(T.IsFinite(clamped.Radius));
                Assert.True(clamped.Radius <= bounds.Width - clamped.Radius);
                Assert.True(clamped.Radius <= bounds.Height - clamped.Radius);
                Assert.True(RoundedRect2D<T>.TryCreate(bounds, tooLarge, out RoundedRect2D<T> created));
                Assert.Equal(clamped, created);
                Assert.True(clamped.Contains(new(floorHalf, floorHalf)));

                // Tiny IEEE distances may round onto the boundary; containment must remain safe.
                _ = clamped.Contains(default);
                _ = clamped.Contains(new(bounds.Width, bounds.Height));
                Assert.False(clamped.Contains(new(-unit, T.Zero)));

                // A fitting radius must not require the unrepresentable half extent.
                T fitting = T.CreateChecked(multiple / 2) * unit;
                Assert.True(RoundedRect2D<T>.TryCreate(bounds, fitting, out RoundedRect2D<T> rounded));
                Assert.Equal(fitting, rounded.Radius);
                Assert.True(rounded.Contains(new(fitting, fitting)));
                _ = rounded.Contains(default);
                _ = rounded.Contains(new(bounds.Width, bounds.Height));

                var square = new RoundedRect2D<T>(bounds, T.Zero);
                Assert.Equal(T.Zero, square.Radius);
                Assert.True(square.Contains(default));
                Assert.True(square.Contains(new(bounds.Width, bounds.Height)));
                Assert.False(square.Contains(new(-unit, T.Zero)));
            }
        }

        foreach (T invalid in new[] { T.NaN, T.PositiveInfinity, T.NegativeInfinity, -unit })
        {
            var bounds = new Rect2D<T>(T.Zero, T.Zero, T.One, T.One);
            Assert.Throws<ArgumentOutOfRangeException>(() => new RoundedRect2D<T>(bounds, invalid));
            Assert.False(RoundedRect2D<T>.TryCreate(bounds, invalid, out RoundedRect2D<T> rejected));
            Assert.Equal(default, rejected);
        }

        // Ordinary exact halves must not be decremented or expanded.
        T three = T.CreateChecked(3);
        T nominalHalf = three / (T.One + T.One);
        var nominal = new RoundedRect2D<T>(new(T.Zero, T.Zero, three, three), three);
        Assert.Equal(nominalHalf, nominal.Radius);
        Assert.True(nominal.Contains(new(nominalHalf, T.Zero)));

        // Even subnormal halves remain representable and clamp successfully.
        var even = new RoundedRect2D<T>(new(T.Zero, T.Zero, unit + unit, unit + unit), T.One);
        Assert.Equal(unit, even.Radius);
        Assert.True(even.Contains(new(unit, unit)));
        Assert.True(even.Contains(new(T.Zero, unit)));
    }

    private static void CheckExtreme<T>(T maximum)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var bounds = new Rect2D<T>(T.Zero, T.Zero, maximum, maximum);
        Assert.True(RoundedRect2D<T>.TryCreate(bounds, maximum, out RoundedRect2D<T> rounded));
        Assert.Equal(maximum / (T.One + T.One), rounded.Radius);
        Assert.True(T.IsFinite(rounded.Radius));
        Assert.True(rounded.Radius <= maximum - rounded.Radius);
        Assert.True(rounded.Contains(new(rounded.Radius, rounded.Radius)));
        Assert.False(rounded.Contains(default));
        var zero = new RoundedRect2D<T>(new(T.Zero, T.Zero, T.Zero, maximum), maximum);
        Assert.Equal(T.Zero, zero.Radius);
        Assert.True(zero.Contains(default));
        Assert.True(zero.Contains(new(T.Zero, maximum)));
        Assert.True(default(RoundedRect2D<T>).Contains(default));
    }
}
