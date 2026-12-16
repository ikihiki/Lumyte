using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks fixed records through public rendering and independent pixel expectations.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Exercises every built-in command and compact paint family on the Vulkan backend.</summary>
    /// <returns>The completed hardware readbacks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanFixedRecordsAsync()
    {
        IGraphicDevice device = _pixelDevices.Vulkan.Device;
        using IDisposable pixelScope = _pixelDevices.Vulkan.Enter();
        await CheckFixedRecordsAsync(device);
    }

    /// <summary>Exercises the identical format with ordered fallback draws on the WGSL backend.</summary>
    /// <returns>The completed hardware readbacks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Wgpu")]
    [GpuFact]
    public async Task WgpuFixedRecordsAsync()
    {
        IGraphicDevice device = _pixelDevices.Wgpu.Device;
        using IDisposable pixelScope = _pixelDevices.Wgpu.Enter();
        await CheckFixedRecordsAsync(device);
    }

    /// <summary>Changes only the public root snapshot and native instance count to select GPU-resident records.</summary>
    /// <returns>The independent first/middle/end/empty range readbacks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanFixedRecordSelectedInstancesAsync()
    {
        using var device = VulkanDevice.Create();
        foreach ((uint first, uint count) in new[] { (0u, 1u), (16u, 5u), (24u, 1u), (25u, 0u) })
        {
            Action<RenderGraphCanvas2D> draw = canvas =>
            {
                for (int i = 0; i < 25; i++)
                {
                    canvas.FillRect(new(i, 0, 1, 1), _white);
                }
            };
            Vector4[] pixels = await RenderAsync(device, 32, 1, draw, useDefaultResources: true, observe: native => new PartitionCommands(native, (first, count)));
            for (int x = 0; x < 32; x++)
            {
                AssertPixel(pixels, 32, x, 0, x >= first && (x - first) < count ? Vector4.One : Vector4.Zero);
            }
        }
    }
}
