using System.Collections.Immutable;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Feature-object snapshots preserve scalar types and stay local to one bounded evaluation.</summary>
public sealed class MapStylePropertiesExpressionTests
{
    private static readonly MapTileFeature _feature = new(42, MapGeometryType.Point, [], [new("name", "Road"), new("rank", 2L), new("active", true), new("none", null!), new("weight", 1.25f), new("__proto__", "safe")]);

    /// <summary>Explicit object get/has and text/image sinks share the same feature snapshot.</summary>
    /// <param name="json">Expression.</param>
    /// <param name="expected">Expected scalar result.</param>
    [Theory]
    [InlineData("""["get","name",["properties"]]""", "Road")]
    [InlineData("""["has","name",["properties"]]""", true)]
    [InlineData("""["has","none",["properties"]]""", true)]
    [InlineData("""["has","missing",["properties"]]""", false)]
    [InlineData("""["get","missing",["properties"]]""", null)]
    [InlineData("""["get","none",["properties"]]""", null)]
    [InlineData("""["get","__proto__",["properties"]]""", "safe")]
    [InlineData("""["typeof",["properties"]]""", "object")]
    [InlineData("""["join",["split",["get","name",["properties"]],"o"],"-"]""", "R-ad")]
    public void Values(string json, object? expected)
    {
        var expression = MapStyleExpression.Parse(json);
        Assert.False(expression.IsFeatureConstant);
        Assert.Equal(expected, expression.Evaluate(_feature, 0));
    }

    /// <summary>Returned objects preserve CLR scalars, exclude feature metadata and cannot be mutated.</summary>
    [Fact]
    public void SnapshotIsolation()
    {
        var expression = MapStyleExpression.Parse("""["properties"]""");
        IReadOnlyDictionary<string, object?> properties = Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(expression.Evaluate(_feature, 0));
        Assert.Equal(6, properties.Count);
        Assert.Equal(2L, Assert.IsType<long>(properties["rank"]));
        Assert.Equal(1.25f, Assert.IsType<float>(properties["weight"]));
        Assert.False(properties.ContainsKey("id"));
        Assert.False(properties.ContainsKey("geometry-type"));
        Assert.Throws<NotSupportedException>(() => ((IDictionary<string, object?>)properties).Add("changed", true));
        MapTileFeature empty = _feature with { Attributes = [] };
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(expression.Evaluate(empty, 0)));
        Assert.Equal("Road", properties["name"]);
        Assert.NotSame(properties, expression.Evaluate(_feature, 0));
        MapTileFeature duplicate = _feature with { Attributes = [new("name", "first"), new("name", "later")] };
        Assert.Equal("first", MapStyleExpression.Parse("""["get","name",["properties"]]""").Evaluate(duplicate, 0));
    }

    /// <summary>Only the first snapshot consumes bounded attribute scans and dictionary scratch.</summary>
    [Fact]
    public void SharedSnapshotAndCapacities()
    {
        MapTileFeature many = _feature with { Attributes = Enumerable.Range(0, 4096).Select(index => new MapTileAttribute("n" + index, index)).ToImmutableArray() };
        Assert.Equal(3d, MapStyleExpression.Parse("""["+",["get","n1",["properties"]],["get","n2",["properties"]]]""").Evaluate(many, 0));
        MapTileFeature tooMany = many with { Attributes = many.Attributes.Add(new("extra", 1)) };
        Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse("""["properties"]""").Evaluate(tooMany, 0));
        MapTileFeature tooLarge = _feature with { Attributes = Enumerable.Range(0, 16).Select(index => new MapTileAttribute("n" + index, new string('a', 16384))).ToImmutableArray() };
        Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse("""["properties"]""").Evaluate(tooLarge, 0));
        MapTileFeature shared = many with { Attributes = many.Attributes.SetItem(4095, new("long", new string('a', 9000))) };
        Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse("""["join",["split",["get","long",["properties"]],"z"],""]""").Evaluate(shared, 0));
        string large = System.Text.Json.JsonSerializer.Serialize(new string('a', 16384));
        string smaller = System.Text.Json.JsonSerializer.Serialize(new string('b', 16200));
        const string Scan = "[\"==\",[\"length\",[\"join\",[\"split\",[\"var\",\"a\"],\";\"],\"\"]],16384]";
        string scans = string.Join(",", Enumerable.Repeat(Scan, 3));
        string exhausted = "[\"let\",\"a\"," + large + ",\"b\"," + smaller + ",[\"case\",[\"all\"," + scans + ",[\"==\",[\"length\",[\"join\",[\"split\",[\"var\",\"b\"],\";\"],\"\"]],16200]],[\"properties\"],null]]";
        Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse(exhausted).Evaluate(_feature with { Attributes = [] }, 0));
        MapTileFeature longKey = _feature with { Attributes = [new(new string('a', 1025), 1)] };
        Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse("""["properties"]""").Evaluate(longKey, 0));
    }

    /// <summary>Mutable containers, nonfinite scalars and foreign values never escape through a shallow object view.</summary>
    /// <param name="kind">Invalid host attribute kind.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void InvalidHostValues(int kind)
    {
        object invalid = kind switch { 0 => double.NaN, 1 => float.PositiveInfinity, 2 => new object?[] { "mutable" }, _ => new Dictionary<string, object?> { ["mutable"] = true } };
        MapTileFeature feature = _feature with { Attributes = _feature.Attributes.Add(new("bad", invalid)) };
        Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse("""["properties"]""").Evaluate(feature, 0));
    }

    /// <summary>Pure gradients and typed image inputs cannot smuggle feature objects into unsupported sinks.</summary>
    [Fact]
    public void DependencyAndImageTyping()
    {
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.ParseLineGradient("""["get","color",["properties"]]"""));
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.ParseImageSelector("""["image",["properties"]]"""));
        MapStyleExpression selector = MapStyleExpression.ParseImageSelector("""["image",["get","name",["properties"]]]""").WithAvailableImages(["Road"]);
        Assert.False(selector.IsFeatureConstant);
        Assert.True(Assert.IsType<MapStyleResolvedImage>(selector.Evaluate(_feature, 0)).Available);
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.Parse("""["properties",1]"""));
    }
}
