using Lumyte.UI.Application.Browser.Benchmark;
using Xunit;

namespace Lumyte.UI.Benchmark.Tests;

/// <summary>Functional-only browser integration; missing prerequisites are explicit real skips.</summary>
[Trait("Execution", "Integration")]
public sealed partial class BrowserApplicationBenchmarkTests
{
    private sealed class BrowserHardwareTheoryAttribute : TheoryAttribute
    {
        public BrowserHardwareTheoryAttribute()
        {
            Skip = BrowserSession.GetUnavailableReason();
        }
    }
}
