using Lumyte.Core.Time;

namespace Lumyte.Animation.Tests;

/// <summary>Verifies instantaneous releases across nested timeline transformations.</summary>
public sealed partial class InstantTraversalRegressionTests
{
    private static Duration Ticks(long ticks) => Duration.FromTicks(ticks);

    private static Tween<float> Instant(float value) => new(value, value, Duration.Zero, AnimationInterpolators.Float, AnimationEasing.Linear);

    private static AnimationTimeline Reverse(AnimationTimeline timeline, int count)
    {
        for (int index = 0; index < count; index++)
        {
            timeline = timeline.Reverse();
        }

        return timeline;
    }
}
