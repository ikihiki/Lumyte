using Lumyte.Animation;

namespace Lumyte.UI.Tests;

/// <summary>Checks real generated animation arguments and surface-owned time, state and notification boundaries.</summary>
public sealed partial class AnimationTests
{
    private sealed class FailingInterpolator : IAnimationInterpolator<float?>
    {
        public float? Interpolate(float? from, float? to, float amount) => throw new ArithmeticException("sample");
    }
}
