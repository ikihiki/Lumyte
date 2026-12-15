using Lumyte.Core.Time;

namespace Lumyte.Animation.Tests;

/// <summary>Verifies paused traversal and contribution priority across repetition boundaries.</summary>
public sealed partial class PlaybackTraversalTests
{
    private static Duration Ticks(long ticks) => Duration.FromTicks(ticks);

    private static Tween<float> Linear(float from, float to, long ticks) => new(from, to, Ticks(ticks), AnimationInterpolators.Float, AnimationEasing.Linear);

    private static AnimationTimeline TwoReleasedTracks(AnimationChannel<float> channel)
    {
        var builder = new AnimationTimelineBuilder();
        builder.Add(Duration.Zero, Linear(0, 10, 5), channel, AnimationFillMode.Release);
        builder.Add(Ticks(5), Linear(10, 20, 5), channel, AnimationFillMode.Release);
        return builder.Build();
    }
}
