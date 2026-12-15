using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Opt-in end-to-end regressions above the native API and shader boundary.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class IntegrationGpuFactAttribute : FactAttribute
{
    /// <summary>Initializes a new instance of the <see cref="IntegrationGpuFactAttribute"/> class.</summary>
    public IntegrationGpuFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("LUMYTE_GRAPHICS_GPU_TESTS") != "1"
            || Environment.GetEnvironmentVariable("LUMYTE_GRAPHICS_INTEGRATION_TESTS") != "1")
        {
            Skip = "Set both LUMYTE_GRAPHICS_GPU_TESTS=1 and LUMYTE_GRAPHICS_INTEGRATION_TESTS=1 for optional end-to-end GPU regressions.";
        }
    }
}
