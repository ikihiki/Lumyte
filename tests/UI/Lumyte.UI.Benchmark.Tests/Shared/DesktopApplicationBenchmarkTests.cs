using Lumyte.UI.Application.Desktop.Benchmark.HostCompletedFrame;
using Xunit;

namespace Lumyte.UI.Benchmark.Tests;

/// <summary>Validates exact completion joins independently of graphics and gates genuine native presentation coverage.</summary>
public sealed partial class DesktopApplicationBenchmarkTests
{
    /// <summary>Reports an actual xUnit skip when explicit owned-display/hardware prerequisites are absent.</summary>
    private sealed class OwnedDesktopTheoryAttribute : TheoryAttribute
    {
        /// <summary>Initializes a new instance of the <see cref="OwnedDesktopTheoryAttribute"/> class.</summary>
        public OwnedDesktopTheoryAttribute()
        {
            Skip = DesktopFrameFixture.UnavailableReason();
        }
    }
}
