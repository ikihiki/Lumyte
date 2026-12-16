using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises ordinary nonpartial unmanaged values without a transfer interface.</summary>
public sealed partial class UnmanagedShaderTransferTests
{
    /// <summary>External numeric elements traverse explicit upload and readback on Vulkan.</summary>
    /// <returns>The completed transfer check.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanExternalNumericElementsTransferWithoutGeneratorAsync()
    {
        using var device = VulkanDevice.Create();
        await TransferExternalElementsAsync(device);
    }

    /// <summary>External numeric elements traverse explicit upload and readback on Wgpu.</summary>
    /// <returns>The completed transfer check.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuExternalNumericElementsTransferWithoutGeneratorAsync()
    {
        using var device = WgpuDevice.Create();
        await TransferExternalElementsAsync(device);
    }

    /// <summary>Enabled managed diagnostics permit a valid Vulkan upload and readback.</summary>
    /// <returns>The completed transfer check.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanValidatedExternalElementsAsync()
    {
        using var raw = VulkanDevice.Create();
        using var device = new ValidationDevice(raw);
        await TransferExternalElementsAsync(device);
    }

    /// <summary>Enabled managed diagnostics permit a valid Wgpu upload and readback.</summary>
    /// <returns>The completed transfer check.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuValidatedExternalElementsAsync()
    {
        using var raw = WgpuDevice.Create();
        using var device = new ValidationDevice(raw);
        await TransferExternalElementsAsync(device);
    }
}
