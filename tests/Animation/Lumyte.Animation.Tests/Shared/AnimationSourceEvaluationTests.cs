using Lumyte.Core.Time;
using static Lumyte.Animation.ComposeAnimation;

namespace Lumyte.Animation.Tests;

/// <summary>Checks shared source graphs reuse evaluations within each independent sample.</summary>
public sealed partial class AnimationSourceEvaluationTests
{
    private static Definitions.Source<float> Constant(float value) => Curve<float>(Ticks(10), AnimationInterpolators.Float)[new AnimationKey<float>(Duration.Zero, value)];

    private static Definitions.Source<Duration> ConstantTime(Duration value) => Curve<Duration>(Ticks(10), AnimationInterpolators.Duration)[new AnimationKey<Duration>(Duration.Zero, value)];

    private static Duration Ticks(long ticks) => Duration.FromTicks(ticks);

    private sealed class CountingSource(Func<Duration, float> sample) : IAnimationSource<float>
    {
        private int _calls;

        /// <inheritdoc />
        public Duration Duration => Ticks(10);

        /// <summary>Gets the number of evaluations.</summary>
        public int Calls => _calls;

        /// <inheritdoc />
        public float Sample(Duration time)
        {
            Interlocked.Increment(ref _calls);
            return sample(time);
        }
    }

    private sealed class CountingInterpolator : IAnimationInterpolator<float>
    {
        /// <summary>Gets the number of interpolations.</summary>
        public int Calls { get; private set; }

        /// <inheritdoc />
        public float Interpolate(float from, float to, float amount)
        {
            Calls++;
            return AnimationInterpolators.Float.Interpolate(from, to, amount);
        }
    }
}
