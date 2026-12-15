using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks conservative shared-dispatch admission without selecting a backend.</summary>
public sealed partial class ScanlineCoverageWaveTests
{
    /// <summary>The packet buffer and all three asset ranges consume binding capacity.</summary>
    [Fact]
    public void CapacityIncludesPacketStorageAndRejectsUnsupportedLimits()
    {
        DeviceCaps caps = new()
        {
            MaxBufferSize = 1024 * 1024,
            MaxStorageBufferBindingSize = 1024 * 1024,
            MaxComputeWorkgroupsPerDimension = 65535,
            ArgumentTableBindingLimits = new() { BufferSlots = 64, BuffersPerDraw = 64 },
        };
        Assert.Equal(16, FillMethodRenderer2D.CoverageWave.MaximumCapacity(caps));
        Assert.Equal(2, FillMethodRenderer2D.CoverageWave.MaximumCapacity(caps with { ArgumentTableBindingLimits = new() { BufferSlots = 7, BuffersPerDraw = 7 } }));
        Assert.Equal(0, FillMethodRenderer2D.CoverageWave.MaximumCapacity(caps with { ArgumentTableBindingLimits = new() { BufferSlots = 6 } }));
        Assert.Equal(2, FillMethodRenderer2D.CoverageWave.MaximumCapacity(caps with { ArgumentTableBindingLimits = new() { CombinedBindings = 9, ReservedBindings = 2 } }));
        Assert.Equal(0, FillMethodRenderer2D.CoverageWave.MaximumCapacity(caps with { MaxBufferSize = 2048 }));
        Assert.Equal(2, FillMethodRenderer2D.CoverageWave.MaximumCapacity(caps with { MaxStorageBufferBindingSize = 4096 }));
        Assert.Equal(0, FillMethodRenderer2D.CoverageWave.MaximumCapacity(caps with { MaxComputeWorkgroupsPerDimension = 1024 }));
        Assert.Equal(0, FillMethodRenderer2D.CoverageWave.MaximumCapacity(caps with { ArgumentTableBindingLimits = new() { MinimumTextureBindings = 2, TexturesPerDraw = 1 } }));
    }
}
