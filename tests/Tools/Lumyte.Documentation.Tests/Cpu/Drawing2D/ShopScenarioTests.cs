using Lumyte.Documentation.Examples.Observatory;
using Xunit;

namespace Lumyte.Documentation.Tests.Drawing2D;

/// <summary>Checks the synthetic source independently of rendering or host timing.</summary>
public sealed class ShopScenarioTests
{
    /// <summary>Sampling order, ranges and seeds have explicit deterministic semantics.</summary>
    [Fact]
    public void QueriesPreserveSourceIdentityAndBudget()
    {
        var source = new ShopScenario();
        IReadOnlyList<ShopSample> points = source.Query(0, 900, 100);
        Assert.InRange(points.Count, 2, 100);
        Assert.Equal(0, points[0].Second);
        Assert.Equal(900, points[^1].Second);
        Assert.Equal(points.OrderBy(point => point.Second), points);
        foreach (ShopSample point in points)
        {
            Assert.Equal(source.Sample(point.Second), point);
            Assert.Equal(new ShopScenario().Sample(point.Second), point);
        }

        Assert.NotEqual(source.Sample(480), new ShopScenario(43).Sample(480));
        Assert.Equal(source.Query(100, 200, 404), Enumerable.Range(100, 101).Select(source.Sample));
        Assert.Equal(source.Query(100, 150, 204).Concat(source.Query(151, 200, 200)), source.Query(100, 200, 404));
    }

    /// <summary>One incident drives all metrics and event markers.</summary>
    [Fact]
    public void IncidentHasCorrelatedMetricsAndRecovery()
    {
        var source = new ShopScenario();
        ShopSample normal = source.Sample(120);
        ShopSample peak = source.Sample(480);
        Assert.True(peak.Requests > normal.Requests);
        Assert.True(peak.P95 > normal.P95 * 4);
        Assert.True(peak.ServerErrors > normal.ServerErrors);
        Assert.True(peak.Degraded);
        Assert.False(source.Sample(720).Degraded);
        Assert.Equal(8, source.Sample(540).Instances);
        Assert.Equal(new[] { 180, 360, 540, 720 }, source.Events.Select(item => item.Second));
        foreach (int second in Enumerable.Range(0, 901))
        {
            ShopSample point = source.Sample(second);
            Assert.True(point.P50 <= point.P95 && point.P95 <= point.P99);
            Assert.InRange(point.ClientErrors + point.ServerErrors, 0, point.Requests);
        }
    }

    /// <summary>Seeking pauses, speed does not jump, end clamps and invalid input fails.</summary>
    [Fact]
    public void ReplayIsExplicitAndFinite()
    {
        var clock = new ReplayClock();
        clock.Seek(0);
        clock.Advance(10);
        Assert.Equal(0, clock.Position);
        clock.Toggle();
        clock.SetSpeed(2);
        clock.Advance(10);
        Assert.Equal(20, clock.Position);
        clock.Seek(895);
        Assert.False(clock.Playing);
        clock.Toggle();
        clock.Advance(10);
        Assert.Equal(900, clock.Position);
        Assert.False(clock.Playing);
        clock.Toggle();
        Assert.True(clock.Playing);
        Assert.Equal(0, clock.Position);
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.Seek(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.Advance(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.SetSpeed(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ShopScenario().Query(5, 4, 100));
    }
}
