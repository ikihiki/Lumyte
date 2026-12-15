using Xunit;

namespace Lumyte.Memory.Tests;

/// <summary>Tests thread-owned CPU chunks, shared ownership and concurrent returns.</summary>
public sealed partial class ThreadChunkTests
{
    /// <summary>A request larger than the preferred chunk is charged for its full requested capacity.</summary>
    /// <returns>Completion of the oversized allocation.</returns>
    [Fact]
    public async Task OversizedRentUsesRequestedCapacityAsync()
    {
        await using MemoryManager manager = CreateManager(100, 32);
        await using IMemoryScope scope = manager.CreateScope("oversized");
        using IMemoryBuffer<int> buffer = await scope.RentAsync<int>(_cpu, 20, MemoryPurpose.Streaming);
        Assert.Equal(20, buffer.Capacity);
        Assert.Equal(20, Segment(buffer).Array!.Length);
        Assert.Equal(80UL, buffer.ChargedBytes);
        Assert.Equal(80UL, manager.GetSnapshot(_cpu).CommittedBytes);
    }
}
