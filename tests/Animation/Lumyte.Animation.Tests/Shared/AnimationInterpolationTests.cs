namespace Lumyte.Animation.Tests;

/// <summary>Checks numeric stability and exact time boundaries of interpolation.</summary>
public sealed partial class AnimationInterpolationTests
{
    private sealed class AmountInterpolator : IAnimationInterpolator<float>
    {
        /// <summary>Returns the supplied amount to expose its boundary behavior.</summary>
        /// <param name="from">The starting value.</param>
        /// <param name="to">The ending value.</param>
        /// <param name="amount">The interpolation amount.</param>
        /// <returns>The unmodified normalized amount.</returns>
        public float Interpolate(float from, float to, float amount) => amount;
    }
}
