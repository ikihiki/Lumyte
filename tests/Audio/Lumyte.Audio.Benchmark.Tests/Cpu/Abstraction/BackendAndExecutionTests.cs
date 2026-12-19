using Lumyte.Audio.Execution.Benchmark;
using Lumyte.Execution;
using Xunit;

namespace Lumyte.Audio.Benchmark.Tests;

/// <summary>Checks retained runtime ownership using the counting fake audio device only.</summary>
public sealed partial class BackendAndExecutionTests
{
    /// <summary>Checks one process-global runtime with a fake audio device and the selected managed owner.</summary>
    [Fact]
    public void RetainedRuntimeExecutesFiniteWavesAndOrderedCleanup()
    {
        OwnerPlacement placement = Environment.GetEnvironmentVariable("LUMYTE_BENCHMARK_OWNER") == "Host" ? OwnerPlacement.Host : OwnerPlacement.Dedicated;
        VerifyRetainedRuntime(new CpuExecutionBenchmarks(), placement);
    }
}
