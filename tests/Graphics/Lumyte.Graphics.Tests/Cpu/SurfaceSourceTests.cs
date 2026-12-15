using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks independent device options and backend surface creation ports.</summary>
public sealed partial class SurfaceSourceTests
{
    /// <summary>Checks device options before any native instance is created.</summary>
    [Fact]
    public void VulkanRejectsInvalidDeviceOptions()
    {
        Assert.Throws<ArgumentNullException>(() => VulkanDevice.Create(null!));
        Assert.Throws<ArgumentNullException>(() => VulkanDevice.Create(new VulkanDeviceDesc { InstanceExtensions = null! }));
        Assert.Throws<ArgumentException>(() => VulkanDevice.Create(new VulkanDeviceDesc { InstanceExtensions = [string.Empty] }));
    }
}
