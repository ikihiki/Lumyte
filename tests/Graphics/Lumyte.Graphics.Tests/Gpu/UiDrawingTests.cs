using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks UI clips, hosted surfaces and complete frame redraw using actual backend pixels.</summary>
public sealed partial class UiDrawingTests
{
    /// <summary>Checks direct UI rendering and successive fixed-content frames on Vulkan.</summary>
    /// <returns>The asynchronous pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [IntegrationGpuFact]
    public async Task VulkanUiClippingAndRedrawAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckFramesAsync(device);
    }

    /// <summary>Checks direct UI rendering and successive fixed-content frames on wgpu.</summary>
    /// <returns>The asynchronous pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [IntegrationGpuFact]
    public async Task WgpuUiClippingAndRedrawAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckFramesAsync(device);
    }
}
