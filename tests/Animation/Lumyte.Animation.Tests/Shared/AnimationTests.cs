using Lumyte.Core.Time;
using Xunit;

namespace Lumyte.Animation.Tests;

/// <summary>Represents animation tests.</summary>
public sealed partial class AnimationTests
{
    private static Duration Ticks(long ticks) => Duration.FromTicks(ticks);

    private static Tween<float> Linear(float from, float to, long ticks) => new(from, to, Ticks(ticks), AnimationInterpolators.Float, AnimationEasing.Linear);

    private static float Get(AnimationOutput output, AnimationChannel<float> channel)
    {
        Assert.True(output.TryGet(channel, out float value));
        return value;
    }

    private static AnimationTimeline Clip(AnimationChannel<float> channel, long ticks)
    {
        var builder = new AnimationTimelineBuilder();
        builder.Add(Duration.Zero, Linear(0, ticks, ticks), channel);
        return builder.Build();
    }

    private static float Evaluate(AnimationTimeline timeline, AnimationChannel<float> channel, long ticks)
    {
        var clock = new ManualClock();
        var playback = new AnimationPlayback(clock, timeline);
        var output = new AnimationOutput();
        playback.Play();
        clock.Advance(Ticks(ticks));
        playback.Update(output, []);
        return Get(output, channel);
    }

    private static AnimationEventOccurrence[] Collect(AnimationTimeline timeline, params long[] steps) => Collect(timeline, AnimationWrapMode.Once, steps);

    private static AnimationEventOccurrence[] Collect(AnimationTimeline timeline, AnimationWrapMode wrap, params long[] steps)
    {
        var clock = new ManualClock();
        var playback = new AnimationPlayback(clock, timeline, wrap);
        var events = new List<AnimationEventOccurrence>();
        playback.Play();
        foreach (long step in steps)
        {
            clock.Advance(Ticks(step));
            playback.Update(new AnimationOutput(), events);
        }

        return [.. events];
    }

    private sealed class CountingClock : IMonotonicClock
    {
        private long _ticks;

        /// <summary>Gets the reads.</summary>
        public int Reads { get; private set; }

        /// <summary>Gets the now.</summary>
        public TimePoint Now
        {
            get
            {
                Reads++;
                return TimePoint.FromTicks(_ticks);
            }
        }

        /// <summary>Advances the monotonic clock by a nonnegative duration.</summary>
        /// <param name="duration">The duration.</param>
        public void Advance(Duration duration) => _ticks += duration.Ticks;

        /// <summary>Performs rewind.</summary>
        public void Rewind() => _ticks = 0;
    }
}
