using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Tests;

/// <summary>Supplies the same public contract suite with the backend selected by the CI lane.</summary>
internal static class GpuContractDevice
{
    internal static string Backend => Environment.GetEnvironmentVariable("LUMYTE_GPU_BACKEND")
        ?? throw new InvalidOperationException("Set LUMYTE_GPU_BACKEND to Vulkan, Wgpu or Direct3D12.");

    internal static ShaderTarget ShaderTarget => Backend switch
    {
        "Vulkan" => Lumyte.Graphics.Abstractions.ShaderTarget.SpirV,
        "Wgpu" => Lumyte.Graphics.Abstractions.ShaderTarget.Wgsl,
        "Direct3D12" => Lumyte.Graphics.Abstractions.ShaderTarget.Dxil,
        _ => throw new InvalidOperationException("Unknown GPU contract backend: " + Backend),
    };

    internal static IDisposable Create(out IGraphicDevice device)
    {
        device = Create();
        return (IDisposable)device;
    }

    internal static IGraphicDevice Create() => Backend switch
    {
        "Vulkan" => Lumyte.Graphics.Vulkan.VulkanDevice.Create(),
        "Wgpu" => Lumyte.Graphics.Wgpu.WgpuDevice.Create(),
#if LUMYTE_GPU_DIRECT3D12
        "Direct3D12" => Lumyte.Graphics.Direct3D12.Direct3D12Device.Create(new() { UseWarp = true, EnableDebugLayer = true }),
#endif
        _ => throw new PlatformNotSupportedException("Unsupported GPU contract backend: " + Backend),
    };
}
