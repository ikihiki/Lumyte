using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks the common capability contract against actual backend devices.</summary>
public sealed partial class DeviceCapsTests
{
    /// <summary>Checks a native wgpu device through the common interface.</summary>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public void WgpuReportsStableCapabilities()
    {
        using var device = WgpuDevice.Create();
        AssertCapabilities(device);
    }

    /// <summary>Checks a Vulkan device through the common interface.</summary>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public void VulkanReportsStableCapabilities()
    {
        using var device = VulkanDevice.Create();
        AssertCapabilities(device);
    }
}
