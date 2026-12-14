using Xunit;

namespace Lumyte.Audio.Benchmark.Tests;

/// <summary>Correctness oracles for the exact benchmark bodies, not timing assertions.</summary>
[Collection("Audio backend serial")]
[Trait("Execution", "Integration")]
public sealed partial class BackendAndExecutionTests
{
    /// <summary>Serializes native contexts and generated static endpoint ownership within this test assembly.</summary>
    [CollectionDefinition("Audio backend serial", DisableParallelization = true)]
    public sealed class AudioBackendCollection
    {
    }

    /// <summary>Native checks are explicit opt-in and still require externally selected null output.</summary>
    public sealed class BenchmarkOpenALFactAttribute : FactAttribute
    {
        /// <summary>Initializes a new instance of the <see cref="BenchmarkOpenALFactAttribute"/> class.</summary>
        public BenchmarkOpenALFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("LUMYTE_BENCHMARK_OPENAL") != "1")
            {
                Skip = "Set LUMYTE_BENCHMARK_OPENAL=1 and ALSOFT_DRIVERS=null before process startup.";
            }
        }
    }
}
