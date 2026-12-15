using Lumyte.Core.Time;
using static Lumyte.Animation.ComposeAnimation;

namespace Lumyte.Animation.Tests;

/// <summary>Represents animation state machine tests.</summary>
public sealed partial class AnimationStateMachineTests
{
    private enum Motion
    {
        /// <summary>Specifies idle.</summary>
        Idle,

        /// <summary>Specifies action.</summary>
        Action,

        /// <summary>Specifies moving.</summary>
        Moving,
    }

    private static Tween<float> Scalar(float from, float to, double seconds = 1) => new(from, to, Duration.FromSeconds(seconds), AnimationInterpolators.Float, AnimationEasing.Linear);

    private static ComposeAnimation.Definitions.Timeline Constant(AnimationChannel<float> channel, float value) => Timeline()[Track<float>(channel, Scalar(value, value))];

    private readonly record struct Input(bool Moving = false);

    private sealed class ObservedClock : IMonotonicClock
    {
        /// <summary>Gets or sets the time.</summary>
        public TimePoint Time { get; set; }

        /// <summary>Gets the reads.</summary>
        public int Reads { get; private set; }

        /// <summary>Gets the now.</summary>
        public TimePoint Now
        {
            get
            {
                Reads++;
                return Time;
            }
        }
    }

    private sealed class CountingSource : IAnimationSource<float>
    {
        /// <summary>Gets the duration reads.</summary>
        public int DurationReads { get; private set; }

        /// <summary>Gets the samples.</summary>
        public int Samples { get; private set; }

        /// <summary>Gets the duration.</summary>
        public Duration Duration
        {
            get
            {
                DurationReads++;
                return Duration.FromSeconds(1);
            }
        }

        /// <summary>Computes a value at a local time within the source duration without side effects.</summary>
        /// <param name="time">The time.</param>
        /// <returns>The computed result.</returns>
        public float Sample(Duration time)
        {
            Samples++;
            return (float)time.TotalSeconds;
        }
    }
}
