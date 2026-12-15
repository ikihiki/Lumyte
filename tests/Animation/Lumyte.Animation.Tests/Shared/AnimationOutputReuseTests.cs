using Lumyte.Core.Time;

namespace Lumyte.Animation.Tests;

/// <summary>Checks contribution lifetimes when outputs reuse slots across states and evaluations.</summary>
public sealed partial class AnimationOutputReuseTests
{
    private static Tween<float> Scalar(float value) => new(value, value, Duration.FromSeconds(1), AnimationInterpolators.Float, AnimationEasing.Linear);
}
