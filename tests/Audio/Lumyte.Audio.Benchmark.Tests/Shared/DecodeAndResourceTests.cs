using Xunit;

namespace Lumyte.Audio.Benchmark.Tests;

/// <summary>Exact PCM and bounded ownership assertions; no timing or GC thresholds.</summary>
public sealed partial class DecodeAndResourceTests
{
    /// <summary>Requires a separate filtered process because audio command ports are process-global.</summary>
    public sealed class ResourcePipelineFactAttribute : FactAttribute
    {
        /// <summary>Initializes a new instance of the <see cref="ResourcePipelineFactAttribute"/> class.</summary>
        public ResourcePipelineFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("LUMYTE_BENCHMARK_RESOURCE_PIPELINE") != "1")
            {
                Skip = "Set LUMYTE_BENCHMARK_RESOURCE_PIPELINE=1 and filter to DiClipPipelineHasBalancedColdAndWarmOwnershipAsync in a separate process.";
            }
        }
    }
}
