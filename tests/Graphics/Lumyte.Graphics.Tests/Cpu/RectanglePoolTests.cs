using Lumyte.Graphics.Benchmarks.Testing;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks outstanding frames cannot borrow the same pooled rectangle storage.</summary>
public sealed partial class RectanglePoolTests
{
    /// <summary>Checks that unrecorded preparations release capacity for reuse and outstanding preparations remain isolated.</summary>
    /// <returns>The asynchronous preparation checks.</returns>
    [Fact]
    public async Task ReturnsOnlyCompletedUsesAsync()
    {
        using var device = new CpuGraphicsDevice();
        await CheckAsync(device);
        Assert.Equal(0, device.Counters.Submissions);
        Assert.Equal(0, device.Counters.LiveResources);
    }
}
