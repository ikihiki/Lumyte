using Lumyte.Core.Time;
using Xunit;

namespace Lumyte.Animation.Tests;

/// <summary>Verifies that finite timing overshoot preserves constant animation values.</summary>
public sealed partial class AnimationExtrapolationRegressionTests
{
    private static void AssertConstant<T>(T value, IAnimationInterpolator<T> interpolator, IAnimationTiming timing)
    {
        var duration = Duration.FromTicks(2);
        AnimationKey<T>[] keys = [new(Duration.Zero, value) { Timing = timing }, new(duration, value)];
        var curve = new AnimationCurve<T>(duration, keys, interpolator);
        Assert.Equal(value, curve.Sample(Duration.Zero));
        Assert.Equal(value, curve.Sample(Duration.FromTicks(1)));
        Assert.Equal(value, curve.Sample(duration));
    }
}
