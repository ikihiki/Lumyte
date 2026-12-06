using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Demand-to-owned-field preparation admits all overlapping CPU capacities before shaping.</summary>
public sealed class TextDemandDistanceTests
{
    /// <summary>Empty finite demand produces an owned empty atlas without invoking the backend.</summary>
    [Fact]
    public void EmptyDemandProducesAtlas()
    {
        var demand = MapLibreTextDemand.Collect(MapLibreStyle.CompileTextField("\"\""), [], [0]);
        MapLibreTextDistanceAtlas atlas = demand.PrepareDistanceAtlas(["Test"], (_, _, _, _, _) => throw new InvalidOperationException(), new(4, 4));
        Assert.Equal(0, atlas.TextCount);
        Assert.Equal(0, atlas.FieldCount);
        Assert.Equal(64, atlas.Pixels.Length);
    }

    /// <summary>Invalid overlapping reservations fail before shaping and cannot overflow admission arithmetic.</summary>
    /// <param name="outline">Requested outline reservation.</param>
    /// <param name="combined">Total reservation.</param>
    [Theory]
    [InlineData(0, 1000000)]
    [InlineData(65536, 65536)]
    [InlineData(long.MaxValue, long.MaxValue)]
    public void CombinedAdmission(long outline, long combined)
    {
        var demand = MapLibreTextDemand.Collect(MapLibreStyle.CompileTextField("\"Text\""), [], [0]);
        int calls = 0;
        Assert.Throws<InvalidOperationException>(() => demand.PrepareDistanceAtlas(
            ["Test"],
            (_, _, _, _, _) =>
            {
                calls++;
                throw new InvalidOperationException();
            },
            new(4, 4),
            maxOutlineBytes: outline,
            maxCombinedBytes: combined));
        Assert.Equal(0, calls);
    }

    /// <summary>Pre-cancellation rejects the entire pipeline before backend invocation.</summary>
    [Fact]
    public void CancellationPrecedesPreparation()
    {
        var demand = MapLibreTextDemand.Collect(MapLibreStyle.CompileTextField("\"\""), [], [0]);
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();
        Assert.Throws<OperationCanceledException>(() => demand.PrepareDistanceAtlas(["Test"], (_, _, _, _, _) => throw new InvalidOperationException(), new(4, 4), cancellationToken: stopped.Token));
    }
}
