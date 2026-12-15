using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks compute parity and allocator lifetime independently of graphics encoders.</summary>
public sealed partial class VulkanDescriptorGenerationTests
{
    /// <summary>Full registration identity and sampled layout metadata invalidate independently.</summary>
    [Fact]
    public void RegistrationSnapshotsPreserveRangesAndSparseShape()
    {
        var table = new VulkanArgumentTable(null!, new() { TextureCapacity = uint.MaxValue, SamplerCapacity = 8, BufferCapacity = 2 });
        var textures = (Dictionary<uint, ArgumentRegistration>)typeof(VulkanArgumentTable).GetField("_textures", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(table)!;
        var buffers = (Dictionary<uint, ArgumentRegistration>)typeof(VulkanArgumentTable).GetField("_buffers", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(table)!;
        textures.Add(7, new(table, 7, new object(), 0, 0, 1, ShaderBufferAccess.ReadOnly));
        buffers.Add(1, new(table, 1, new object(), 16, 32, 2, ShaderBufferAccess.ReadOnly));
        IShaderReference[] first = table.SnapshotRegistrations();
        Assert.Same(first, table.SnapshotRegistrations());
        Assert.Equal(new DescriptorLayoutKey(8, 1), table.LayoutKey);
        Assert.Equal(table.LayoutKey, table.LayoutKey);
        Assert.Equal(1, table.SnapshotBuildCount);
        Assert.Equal(1, table.LayoutScanCount);
        table.ReleaseBuffer(1);
        IShaderReference[] second = table.SnapshotRegistrations();
        Assert.NotSame(first, second);
        Assert.Equal(16UL, first.Single(r => r.Slot == 1).OffsetInBytes);
        Assert.Single(second);
        Assert.Equal(new DescriptorLayoutKey(8, 1), table.LayoutKey);
        Assert.Equal(1, table.LayoutScanCount);
        table.ReleaseBuffer(1);
        Assert.Same(second, table.SnapshotRegistrations());
        table.ReleaseTexture(7);
        Assert.Empty(table.SnapshotRegistrations());
        Assert.Equal(new DescriptorLayoutKey(1, 1), table.LayoutKey);
        Assert.Equal(2, table.LayoutScanCount);
        textures.Add(uint.MaxValue, new(table, uint.MaxValue, new object(), 0, 0, 1, ShaderBufferAccess.ReadOnly));
        typeof(VulkanArgumentTable).GetField("_layoutKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(table, null);
        Assert.Throws<OverflowException>(() => table.LayoutKey);
        Assert.Equal(2, table.LayoutScanCount);
        table.Dispose();
        Assert.Throws<ObjectDisposedException>(() => table.SnapshotRegistrations());
        Assert.Throws<ObjectDisposedException>(() => table.LayoutKey);
    }
}
