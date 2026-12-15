using Lumyte.Graphics.Drawing2D.RenderGraph;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks shared packet range alignment, fragmentation and reclamation.</summary>
public sealed partial class PacketRangeTests
{
    /// <summary>Live ranges remain disjoint and freed neighboring regions coalesce.</summary>
    [Fact]
    public void ReusesAlignedRangesWithoutMovingLivePackets()
    {
        var ranges = new DrawingPacketRanges2D(64);
        Assert.Equal(0ul, ranges.Rent(7, 8));
        Assert.Equal(8ul, ranges.Rent(11, 8));
        Assert.Equal(24ul, ranges.Rent(32, 8));
        Assert.Null(ranges.Rent(9, 8));
        ranges.Return(8, 11);
        Assert.Equal(8ul, ranges.Rent(16, 8));
        ranges.Return(8, 16);
        ranges.Return(0, 7);
        ranges.Return(24, 32);
        Assert.Equal(0ul, ranges.Rent(64, 8));
    }
}
