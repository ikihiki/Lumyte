using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Bounded feature/zoom expression evaluation independent of JSON lifetime.</summary>
public sealed class MapStyleExpressionTests
{
    private static readonly MapTileFeature _feature = new(42, MapGeometryType.Point, [], [new("kind", "park"), new("rank", 2L)]);

    /// <summary>Numbers, branches and zoom functions evaluate without implicit scalar equality coercion.</summary>
    /// <param name="json">Expression.</param>
    /// <param name="expected">Expected numeric result at zoom five.</param>
    [Theory]
    [InlineData("[\"+\",[\"get\",\"rank\"],3]", 5)]
    [InlineData("[\"case\",[\"has\",\"missing\"],99,4]", 4)]
    [InlineData("[\"match\",[\"get\",\"kind\"],[\"park\",\"forest\"],7,1]", 7)]
    [InlineData("[\"step\",[\"zoom\"],1,4,2,6,3]", 2)]
    [InlineData("[\"interpolate\",[\"linear\"],[\"zoom\"],0,2,10,6]", 4)]
    [InlineData("[\"interpolate\",[\"exponential\",2],[\"zoom\"],0,0,10,1023]", 31)]
    [InlineData("[\"to-number\",\"invalid\",\"12\"]", 12)]
    [InlineData("[\"case\",[\"==\",[\"get\",\"rank\"],\"2\"],99,1]", 1)]
    [InlineData("[\"let\",\"rank\",[\"get\",\"rank\"],[\"*\",[\"var\",\"rank\"],5]]", 10)]
    [InlineData("[\"coalesce\",[\"get\",\"missing\"],8]", 8)]
    public void NumericResults(string json, double expected)
        => Assert.Equal(expected, Convert.ToDouble(MapStyleExpression.Parse(json).Evaluate(_feature, 5)), 6);

    /// <summary>Unused branches are not evaluated and numeric equality spans MVT numeric types.</summary>
    [Fact]
    public void LazyBranches()
    {
        Assert.Equal(true, MapStyleExpression.Parse("""["any",["==",["get","rank"],2],["==",["/",1,0],0]]""").Evaluate(_feature, 5));
        Assert.Equal("PARK42", MapStyleExpression.Parse("""["concat",["upcase",["get","kind"]],["to-string",["id"]]]""").Evaluate(_feature, 5));
    }

    /// <summary>Color values interpolate as RGBA rather than attempting string arithmetic.</summary>
    [Fact]
    public void ColorInterpolation()
    {
        object? value = MapStyleExpression.Parse("""["interpolate",["linear"],["zoom"],0,"#000000",10,"rgb(255,255,255)"]""").Evaluate(_feature, 5);
        Assert.Equal(new SRgba<float>(0.5f, 0.5f, 0.5f, 1), value);
    }

    /// <summary>Unknown syntax and unordered stops fail during compilation.</summary>
    /// <param name="json">Invalid expression.</param>
    [Theory]
    [InlineData("[\"unknown\",1]")]
    [InlineData("[\"get\"]")]
    [InlineData("[\"interpolate\",[\"linear\"],[\"zoom\"],10,1,0,2]")]
    [InlineData("[\"step\",[\"zoom\"],1,2,3,2,4]")]
    public void RejectsInvalidSyntax(string json) => Assert.Throws<NotSupportedException>(() => MapStyleExpression.Parse(json));
}
