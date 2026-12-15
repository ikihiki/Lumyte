using Xunit;

namespace Lumyte.Core.Benchmark.Tests;

/// <summary>Deterministic acceptance for the numeric, memory and document workloads.</summary>
public partial class NumericMemoryTextTests
{
    /// <summary>Executes finite chunk, reservation and dependency-injection lifetime checks.</summary>
    [Trait("Execution", "Integration")]
    [Fact]
    public void MemoryContracts() => Lumyte.Memory.Benchmark.BenchmarkChecks.Verify();
}
