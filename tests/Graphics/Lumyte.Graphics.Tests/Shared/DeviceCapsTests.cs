using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks the common capability contract against actual backend devices.</summary>
public sealed partial class DeviceCapsTests
{
    private static void AssertCapabilities(IGraphicDevice device)
    {
        DeviceCaps caps = device.Caps;
        Assert.True(caps.MaxBufferSize > 0);
        Assert.InRange(caps.MaxStorageBufferBindingSize, 1UL, caps.MaxBufferSize);
        Assert.True(caps.MaxTextureDimension2D > 0);
        Assert.True(caps.MaxColorAttachments > 0);
        Assert.True(caps.MaxSampledTexturesPerStage > 0);
        Assert.True(caps.MaxSamplersPerStage > 0);
        Assert.True(caps.MaxUniformBuffersPerStage > 0);
        Assert.True(caps.MaxStorageBuffersPerStage > 0);
        Assert.True(caps.MaxComputeInvocationsPerWorkgroup > 0);
        AssertPowerOfTwo(caps.CopyBufferOffsetAlignment);
        AssertPowerOfTwo(caps.CopyBufferSizeAlignment);
        AssertPowerOfTwo(caps.CopyBytesPerRowAlignment);
        AssertPowerOfTwo(caps.StorageBufferOffsetAlignment);
        Assert.Equal(GraphicsFeatures.None, caps.Features & ~(GraphicsFeatures.IndirectDraw | GraphicsFeatures.AnisotropicFiltering | GraphicsFeatures.DepthBiasClamp | GraphicsFeatures.MeshShader | GraphicsFeatures.TaskShader));
        bool mesh = (caps.Features & GraphicsFeatures.MeshShader) != 0;
        bool task = (caps.Features & GraphicsFeatures.TaskShader) != 0;
        Assert.Equal(mesh, caps.MeshShaderLimits is not null);
        Assert.Equal(task, caps.TaskShaderLimits is not null);
        Assert.False(task && !mesh);

        Assert.Same(caps, device.Caps);
        DeviceCaps changed = caps with { MaxBufferSize = 0 };
        Assert.Equal(0UL, changed.MaxBufferSize);
        Assert.Same(caps, device.Caps);
        Assert.True(device.Caps.MaxBufferSize > 0);
    }

    private static void AssertPowerOfTwo(uint value)
    {
        Assert.True(value > 0);
        Assert.Equal(0U, value & (value - 1));
    }
}
