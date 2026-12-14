using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks GPU opt-in without creating a device.</summary>
public sealed partial class GpuTestPolicyTests
{
    /// <summary>Upper-layer integrations require a separate opt-in from API and shader checks.</summary>
    /// <param name="gpu">API/shader opt-in.</param>
    /// <param name="integration">Upper-layer integration opt-in.</param>
    [Theory]
    [InlineData(null, null)]
    [InlineData("1", null)]
    [InlineData(null, "1")]
    [InlineData("1", "1")]
    [InlineData("0", "1")]
    public void IntegrationRequiresBothFlags(string? gpu, string? integration)
    {
        const string Gpu = "LUMYTE_GRAPHICS_GPU_TESTS";
        const string Integration = "LUMYTE_GRAPHICS_INTEGRATION_TESTS";
        string? previousGpu = Environment.GetEnvironmentVariable(Gpu);
        string? previousIntegration = Environment.GetEnvironmentVariable(Integration);
        try
        {
            Environment.SetEnvironmentVariable(Gpu, gpu);
            Environment.SetEnvironmentVariable(Integration, integration);
            Assert.Equal(gpu == "1", new GpuFactAttribute().Skip is null);
            Assert.Equal(gpu == "1" && integration == "1", new IntegrationGpuFactAttribute().Skip is null);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Gpu, previousGpu);
            Environment.SetEnvironmentVariable(Integration, previousIntegration);
        }
    }
}
