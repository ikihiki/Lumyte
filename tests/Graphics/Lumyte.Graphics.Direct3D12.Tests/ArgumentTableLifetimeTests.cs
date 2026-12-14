using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Checks table-owned mutable descriptor blocks and recorded-command retention.</summary>
[Trait("Execution", "Integration")]
public sealed class ArgumentTableLifetimeTests
{
    /// <summary>Updates retain one stable descriptor block, and disposal waits for every command lease.</summary>
    [AgilityFact]
    [Trait("Execution", "Gpu")]
    public void TableUpdatesBindingInPlaceAndCommandsRetainItsAllocation()
    {
        using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        using IGraphicsBuffer<uint> firstBuffer = device.CreateBuffer<uint>(new() { Count = 4, Usage = BufferUsage.ShaderRead });
        using IGraphicsBuffer<uint> secondBuffer = device.CreateBuffer<uint>(new() { Count = 4, Usage = BufferUsage.ShaderRead });
        using var table = new Direct3D12ArgumentTable(device, new() { BufferCapacity = 2 });
        table.WriteBuffer(0, firstBuffer.SliceElements(0, 4));
        IShaderReference[] firstSnapshot = table.SnapshotRegistrations();
        Direct3D12ShaderBinding first = table.GetBinding(firstSnapshot);
        using var commands = (Direct3D12CommandBuffer)device.CreateCommandBuffer(new());
        using var other = (Direct3D12CommandBuffer)device.CreateCommandBuffer(new());
        commands.KeepArgumentBinding(first);
        commands.KeepArgumentBinding(first);
        other.KeepArgumentBinding(first);
        Assert.Equal(1, device.ArgumentStatistics.BindingsBuilt);
        Assert.Equal(1UL, device.ArgumentStatistics.LiveBindings);
        table.WriteBuffer(0, firstBuffer.SliceElements(0, 4));
        table.ReleaseBuffer(1);
        Assert.Same(firstSnapshot, table.SnapshotRegistrations());
        Assert.Same(first, table.GetBinding(table.SnapshotRegistrations()));
        table.WriteBuffer(0, secondBuffer.SliceElements(0, 4));
        Direct3D12ShaderBinding replacement = table.GetBinding(table.SnapshotRegistrations());
        Assert.Same(first, replacement);
        Assert.Equal(1, device.ArgumentStatistics.BindingsBuilt);
        Assert.Same(firstBuffer, Assert.Single(firstSnapshot).Resource);
        Assert.Equal(1UL, device.ArgumentStatistics.LiveBindings);
        table.Dispose();
        Assert.Equal(1UL, device.ArgumentStatistics.LiveBindings);
        commands.Dispose();
        Assert.Equal(1UL, device.ArgumentStatistics.LiveBindings);
        Assert.NotEqual(nint.Zero, first.Native);
        other.Dispose();
        Assert.Equal(0UL, device.ArgumentStatistics.LiveBindings);
        Assert.Equal(nint.Zero, first.Native);
        Assert.Equal(nint.Zero, replacement.Native);
        using var next = new Direct3D12ArgumentTable(device, new() { BufferCapacity = 1 });
        next.WriteBuffer(0, secondBuffer.SliceElements(0, 4));
        next.GetBinding(next.SnapshotRegistrations());
        Assert.Equal(1UL, device.ArgumentStatistics.HeapPages);
        Assert.Equal(1UL, device.ArgumentStatistics.LiveBindings);
    }

    /// <summary>A cached native descriptor does not hide disposal of its borrowed resource.</summary>
    [AgilityFact]
    [Trait("Execution", "Gpu")]
    public void CachedBindingStillValidatesBorrowedResources()
    {
        using var device = Direct3D12Device.Create();
        using IGraphicsBuffer<uint> buffer = device.CreateBuffer<uint>(new() { Count = 4, Usage = BufferUsage.ShaderRead });
        using var table = new Direct3D12ArgumentTable(device, new() { BufferCapacity = 1 });
        table.WriteBuffer(0, buffer.SliceElements(0, 4));
        Direct3D12ShaderBinding binding = table.GetBinding(table.SnapshotRegistrations());
        binding.ValidateResources();
        buffer.Dispose();
        Assert.Throws<ObjectDisposedException>(() => binding.ValidateResources());
    }
}
