using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Compares instanced rectangles with the original per-command evaluator.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks ordering, coverage, clip and fallback boundaries on wgpu.</summary>
    /// <returns>The asynchronous pixel comparisons.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuRectangleBatchPixelsAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckRectangleBatchAsync(device);
    }

    /// <summary>Checks ordering, coverage, clip and fallback boundaries on Vulkan.</summary>
    /// <returns>The asynchronous pixel comparisons.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanRectangleBatchPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckRectangleBatchAsync(device);
    }
}
