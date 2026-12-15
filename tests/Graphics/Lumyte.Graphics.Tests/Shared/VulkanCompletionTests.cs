using Lumyte.Graphics.Vulkan;
using Silk.NET.Vulkan;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks native completion dispatch without timing-dependent assertions.</summary>
public sealed partial class VulkanCompletionTests
{
    private static unsafe Fence CreateFence(VulkanDevice device)
    {
        var info = new FenceCreateInfo { SType = StructureType.FenceCreateInfo };
        Assert.Equal(Result.Success, device.Api.CreateFence(device.NativeDevice, &info, null, out Fence fence));
        return fence;
    }

    private static unsafe void SignalFence(VulkanDevice device, Fence fence)
        => Assert.Equal(Result.Success, device.Api.QueueSubmit(device.NativeQueue, 0, null, fence));
}
