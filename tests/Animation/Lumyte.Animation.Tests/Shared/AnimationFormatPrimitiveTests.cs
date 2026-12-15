using Lumyte.Core.Time;

namespace Lumyte.Animation.Tests;

/// <summary>Checks format-independent timing, tangent interpolation and composed value sources.</summary>
public sealed partial class AnimationFormatPrimitiveTests
{
    private static Duration Ticks(long value) => Duration.FromTicks(value);

    private static Tween<float> Scalar(float from, float to, Duration? duration = null) => new(from, to, duration ?? Ticks(10), AnimationInterpolators.Float, AnimationEasing.Linear);

    private sealed class ThrowingTiming : IAnimationTiming
    {
        /// <inheritdoc />
        public double Transform(double amount) => throw new InvalidOperationException("Held keys must not evaluate timing.");
    }

    private sealed class NonFiniteTiming : IAnimationTiming
    {
        /// <inheritdoc />
        public double Transform(double amount) => double.NaN;
    }

    private sealed class ThrowingSource<T>(Duration duration) : IAnimationSource<T>
    {
        /// <inheritdoc />
        public Duration Duration { get; } = duration;

        /// <inheritdoc />
        public T Sample(Duration time) => throw new InvalidOperationException("Unused blend source.");
    }
}
