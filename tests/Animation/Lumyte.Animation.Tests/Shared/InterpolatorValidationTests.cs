using Lumyte.Mathematics.Colors;

namespace Lumyte.Animation.Tests;

/// <summary>Checks optional operation-specific validation independently of stored numeric representations.</summary>
public sealed partial class InterpolatorValidationTests
{
    private sealed class NonnegativeInterpolator : IAnimationInterpolator<int>
    {
        public void Validate(int value)
        {
            if (value < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }
        }

        public int Interpolate(int from, int to, float amount) => from;
    }

    private sealed class LegacyIntInterpolator : IAnimationInterpolator<int>
    {
        public int Interpolate(int from, int to, float amount) => from;
    }

    private sealed class LegacyRawInterpolator : IAnimationInterpolator<LRgba<float>>
    {
        public LRgba<float> Interpolate(LRgba<float> from, LRgba<float> to, float amount) => from;
    }
}
