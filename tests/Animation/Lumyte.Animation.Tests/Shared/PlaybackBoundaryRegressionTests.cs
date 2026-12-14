using Lumyte.Core.Time;

namespace Lumyte.Animation.Tests;

/// <summary>Checks event clocks and traversal at fractional and maximum tick positions.</summary>
public sealed partial class PlaybackBoundaryRegressionTests
{
    private static Duration Ticks(long ticks) => Duration.FromTicks(ticks);
}
