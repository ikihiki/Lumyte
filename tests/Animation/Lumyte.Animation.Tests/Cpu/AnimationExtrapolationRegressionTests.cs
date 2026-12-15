using System.Numerics;
using Xunit;

namespace Lumyte.Animation.Tests;

/// <summary>Verifies that finite timing overshoot preserves constant animation values.</summary>
public sealed partial class AnimationExtrapolationRegressionTests
{
    /// <summary>Samples standard interpolators through large, valid Bezier timing controls.</summary>
    /// <param name="control">The finite vertical Bezier control.</param>
    [Theory]
    [InlineData(-1e20)]
    [InlineData(1e20)]
    public void ConstantCurvesSurviveExtremeFiniteTimingOvershoot(double control)
    {
        IAnimationTiming timing = AnimationTimings.CubicBezier(0, control, 1, control);
        AssertConstant(1f, AnimationInterpolators.Float, timing);
        AssertConstant(new Vector2(1, float.MaxValue), AnimationInterpolators.Vector2, timing);
        AssertConstant(new Vector3(1, float.MaxValue, float.Epsilon), AnimationInterpolators.Vector3, timing);
        AssertConstant(new Vector4(1, float.MaxValue, float.Epsilon, float.MinValue), AnimationInterpolators.Vector4, timing);
        AssertConstant(Quaternion.Identity, AnimationInterpolators.Quaternion, timing);
        AssertConstant(new Quaternion(0.5f, 0.5f, 0.5f, 0.5f), AnimationInterpolators.Quaternion, timing);
    }
}
