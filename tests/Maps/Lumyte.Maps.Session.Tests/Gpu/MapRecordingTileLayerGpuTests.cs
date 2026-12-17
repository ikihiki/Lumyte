using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Exercises maps through the per-element image contract with real tile workers.</summary>
public sealed partial class MapRecordingTests
{
    /// <summary>Two mounted maps can render independently and one can move while its old image is still borrowed.</summary>
    /// <returns>Checks per-host identity, transfer and release.</returns>
    [Trait("GpuBackend", "Direct3D12")]
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task TiledMapLayersSurviveHostTransferAsync()
    {
        using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        await CheckTransferAsync(device);
    }

    /// <summary>Exercises the same public tiled view on Vulkan.</summary>
    /// <returns>Completion of the host transfer.</returns>
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task VulkanTiledMapLayersSurviveHostTransferAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckTransferAsync(device);
    }

    /// <summary>Exercises the same public tiled view on WebGPU.</summary>
    /// <returns>Completion of the host transfer.</returns>
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task WgpuTiledMapLayersSurviveHostTransferAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckTransferAsync(device);
    }
}
