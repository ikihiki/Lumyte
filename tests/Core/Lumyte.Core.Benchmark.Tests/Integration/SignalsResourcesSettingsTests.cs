using Xunit;

namespace Lumyte.Core.Benchmark.Tests;

/// <summary>Checks benchmark semantics without timing or allocation thresholds.</summary>
public sealed partial class SignalsResourcesSettingsTests
{
    /// <summary>Runs deterministic checks from all three target executables.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void TargetOracles()
    {
        Lumyte.Signals.Benchmark.BenchmarkChecks.Verify();
        Lumyte.Resources.Benchmark.BenchmarkChecks.Verify();
        Lumyte.Settings.Benchmark.BenchmarkChecks.Verify();
    }
}
