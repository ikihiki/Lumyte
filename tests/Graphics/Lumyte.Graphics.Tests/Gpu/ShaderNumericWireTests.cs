using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks explicit C# numeric wire layout authority without runtime codec repacking.</summary>
public sealed partial class ShaderNumericWireTests
{
    /// <summary>Backend creation and direct uploads accept an ordinary explicit numeric type without a codec.</summary>
    /// <returns>The completion of native upload mapping and immutable metadata checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [GpuFact]
    public async Task VulkanNumericWireConstructionDoesNotCaptureCodecAsync()
    {
        using var device = VulkanDevice.Create();
        var value = new Wire(17, -2, 3, Vector2.One, Vector3.One, Vector4.One, Matrix4x4.Identity);
        using IGraphicsBuffer<Wire> upload = ((IGraphicDevice)device).CreateBuffer<Wire>(new() { Count = 2, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
        await upload.MapAsync();
        upload.CopyFrom([value, value with { Unsigned = 29 }]);
        Wire[] first = await ReadUploadAsync(device, upload);
        upload.CopyFrom([value with { Unsigned = 41 }]);
        Wire[] later = await ReadUploadAsync(device, upload);
        upload.Unmap();
        Assert.Equal(17u, first[0].Unsigned);
        Assert.Equal(29u, first[1].Unsigned);
        Assert.Equal(41u, later[0].Unsigned);
        Assert.Equal(value, first[0]);
        Assert.Equal(224UL, upload.SizeInBytes);
        Assert.False(typeof(IShaderArguments).IsAssignableFrom(typeof(Wire)));
    }
}
