using Xunit;

namespace Lumyte.Graphics.Benchmark.Tests;

/// <summary>Opt-in real-hardware pixel and bounded frame-lifetime checks, never timing assertions.</summary>
public sealed partial class GpuIntegratedBenchmarkTests
{
    /// <summary>Reports a genuine xUnit skip unless real-GPU execution is explicitly requested.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class IntegrationGpuFactAttribute : FactAttribute
    {
        /// <summary>Initializes a new instance of the <see cref="IntegrationGpuFactAttribute"/> class.</summary>
        public IntegrationGpuFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("LUMYTE_GRAPHICS_INTEGRATION_GPU") != "1")
            {
                Skip = "Requires LUMYTE_GRAPHICS_INTEGRATION_GPU=1 and the explicit Radeon hardware manifest; no software fallback.";
            }
        }
    }
}
