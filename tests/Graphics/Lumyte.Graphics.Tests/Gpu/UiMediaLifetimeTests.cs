using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks borrowed media lifetime and actual pixels on explicitly enabled native backends.</summary>
public sealed partial class UiMediaLifetimeTests
{
    /// <summary>Runs media ownership, preparation and snapshot equivalence on Vulkan.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanBorrowedMediaSurvivesUntilGpuCompletionAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckAsync(device);
    }

    /// <summary>Runs media ownership, preparation and snapshot equivalence on wgpu.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuBorrowedMediaSurvivesUntilGpuCompletionAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckAsync(device);
    }
}
