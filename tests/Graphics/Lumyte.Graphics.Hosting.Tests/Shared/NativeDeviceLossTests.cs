using System.Runtime.CompilerServices;
using Ahjo.Wgpu.Native;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;
using A = Ahjo.Wgpu;

namespace Lumyte.Graphics.Hosting.Tests;

/// <summary>Tests native WebGPU loss callbacks and Vulkan loss retirement against real devices.</summary>
public sealed partial class NativeDeviceLossTests
{
    internal static unsafe void Destroy(WgpuDevice device)
    {
        A.Device nativeDevice = GetNativeDevice(device);
        WGPU.wgpuDeviceDestroy(nativeDevice.Handle);

        // wgpu-native reports the destroyed-device error at the next native operation.
        var desc = new WGPUCommandEncoderDescriptor { label = new() { length = nuint.MaxValue } };
        WGPUCommandEncoderImpl* encoder = WGPU.wgpuDeviceCreateCommandEncoder(nativeDevice.Handle, &desc);
        if (encoder != null)
        {
            WGPU.wgpuCommandEncoderRelease(encoder);
        }
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_NativeDevice")]
    private static extern A.Device GetNativeDevice(WgpuDevice device);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CheckResult")]
    private static extern void CheckResult(VulkanDevice device, Silk.NET.Vulkan.Result result, string operation);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "ReportLoss")]
    private static extern void ReportLoss(VulkanDevice device, string message);

    private static async Task AssertRepeatedDisposalAsync(IGraphicDevice device, Action lose)
    {
        IDisposable[] released =
        [
            device.CreateBuffer(new BufferDesc<int> { Count = 4, Usage = BufferUsage.CopyDestination }),
            device.CreateTexture(new() { Width = 1, Height = 1, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination }),
            device.CreateSampler(new()),
            device.CreateCommandBuffer(new()),
        ];
        foreach (IDisposable resource in released)
        {
            resource.Dispose();
        }

        using IGraphicsBuffer<int> live = device.CreateBuffer(new BufferDesc<int> { Count = 4, Usage = BufferUsage.CopyDestination });
        lose();
        bool retired = false;
        try
        {
            Assert.Equal(GraphicsDeviceStatus.Lost, device.Status);
            foreach (IDisposable resource in released)
            {
                resource.Dispose();
            }

            await device.WaitForRetirementAsync();
            retired = true;
            live.Dispose();
        }
        finally
        {
            if (!retired)
            {
                await device.WaitForRetirementAsync();
            }
        }
    }
}
