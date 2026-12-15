using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Reflection-free bounded JSON conversion used by trimmed Browser style expressions.</summary>
public sealed class MapStyleJsonConversionTests
{
    /// <summary>Known scalar, array and object cases preserve existing compact serialization semantics.</summary>
    /// <param name="json">Pure expression.</param>
    /// <param name="expected">Exact string output.</param>
    [Theory]
    [InlineData("""["to-string",["literal",{"a":[null,true,1.25],"b":"日本😀"}]]""", """{"a":[null,true,1.25],"b":"日本😀"}""")]
    [InlineData("""["to-string",["literal",["quote\"","slash\\","<>&"]]]""", """["quote\"","slash\\","<>&"]""")]
    [InlineData("""["to-string",["literal",[]]]""", "[]")]
    [InlineData("""["to-string",["literal",{}]]""", "{}")]
    public void CompactKnownValues(string json, string expected)
    {
        var expression = MapStyleExpression.Parse(json);
        Assert.Equal(expected, expression.Evaluate(new(null, MapGeometryType.Point, [], []), 0));
    }

    /// <summary>Feature integer identities are not narrowed through floating point when serializing objects.</summary>
    [Fact]
    public void IntegerPrecisionAndResultCapacity()
    {
        var feature = new MapTileFeature(null, MapGeometryType.Point, [], [new("id", ulong.MaxValue)]);
        Assert.Equal("{\"id\":18446744073709551615}", MapStyleExpression.Parse("""["to-string",["properties"]]""").Evaluate(feature, 0));
        string literal = System.Text.Json.JsonSerializer.Serialize(Enumerable.Repeat(new string('x', 2000), 10).ToArray());
        var expression = MapStyleExpression.Parse("[\"to-string\",[\"literal\"," + literal + "]]");
        Assert.Throws<InvalidOperationException>(() => expression.Evaluate(feature, 0));
    }
}
