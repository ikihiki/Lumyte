using Lumyte.Graphics.Text;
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

    /// <summary>Layer tokens, transforms and typography reach field preparation without retaining mutable inputs.</summary>
    [Fact]
    public void LayerPreparationSharesTypography()
    {
        const string Layer = """{"id":"labels","type":"symbol","layout":{"text-field":"{name}","text-transform":"uppercase","text-letter-spacing":0.25}}""";
        int calls = 0;
        MapLibreTextDistanceAtlas atlas = MapLibreTextDemand.PrepareLayerDistanceAtlas(
            Layer,
            [new(1, MapGeometryType.Point, [], [new("name", "alpha")])],
            [0, 1],
            ["Test"],
            (text, _, _, options, _) =>
            {
                calls++;
                Assert.Equal("ALPHA", text);
                Assert.Equal(0.25f, options.LetterSpacing);
                return TextLayout2D.FromDrawings(text, new(0, 0, 8, 8), new(0, 0, 8, 8), 1, []);
            },
            new(4, 4));
        Assert.Equal(1, calls);
        Assert.Equal(1, atlas.TextCount);
        Assert.Equal(0, atlas.FieldCount);
    }

    /// <summary>Invalid reservation and pre-stop fail before feature enumeration or backend work.</summary>
    [Fact]
    public void LayerAdmissionPrecedesEnumeration()
    {
        const string Layer = """{"id":"labels","type":"symbol","layout":{"text-field":"x"}}""";
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.PrepareLayerDistanceAtlas(
            Layer, null!, [0], ["Test"], (_, _, _, _, _) => throw new Exception(), new(4, 4), maxCombinedBytes: 1));
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapLibreTextDemand.PrepareLayerDistanceAtlas(
            null!, null!, null!, null!, null!, null!, cancellationToken: stopped.Token));
    }
}
