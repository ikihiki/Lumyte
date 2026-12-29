using Lumyte.Documentation.Examples.Observatory;
using Xunit;

namespace Lumyte.Documentation.Tests.Drawing2D;

/// <summary>Checks progressive source data without a dashboard, drawing host or GPU.</summary>
public sealed class ShopReplayDataTests
{
    /// <summary>Only reached seconds are generated, repeats are stable, and rewind removes later samples.</summary>
    [Fact]
    public void ObservationsAppendDeterministicallyAndRewind()
    {
        var data = new ShopReplayData();
        Assert.Empty(data.Samples);
        data.Update(0);
        Assert.Single(data.Samples);
        data.Update(10.9);
        Assert.Equal(11, data.Samples.Count);
        Assert.Equal(10, data.Samples[^1].Second);
        ShopSample[] before = data.Samples.ToArray();
        data.Update(10.9);
        Assert.Equal(before, data.Samples);
        data.Update(2);
        Assert.Equal(3, data.Samples.Count);
        data.Update(10.9);
        Assert.Equal(before, data.Samples);
        data.Update(900);
        Assert.Equal(901, data.Samples.Count);
        Assert.Equal(Enumerable.Range(0, 901).Select(new ShopScenario().Sample), data.Samples);
    }

    /// <summary>Invalid clocks cannot mutate the observed prefix.</summary>
    [Fact]
    public void InvalidPositionsPreserveExistingData()
    {
        var data = new ShopReplayData();
        data.Update(20);
        foreach (double value in new[] { double.NaN, double.PositiveInfinity, -1, 901 })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => data.Update(value));
            Assert.Equal(21, data.Samples.Count);
        }
    }
}
