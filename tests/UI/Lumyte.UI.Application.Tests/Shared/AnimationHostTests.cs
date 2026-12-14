using Lumyte.Core.Time;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks the real standard host drives animations without consumer frame callbacks.</summary>
public sealed partial class AnimationHostTests
{
    private sealed class FailingClock : IMonotonicClock
    {
        public TimePoint Now => throw new ArithmeticException("clock-failed");
    }
}
