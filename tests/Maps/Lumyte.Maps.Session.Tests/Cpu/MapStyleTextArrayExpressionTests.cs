using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Ordinal string-array operators preserve UTF-16 and share bounded evaluation work.</summary>
public sealed class MapStyleTextArrayExpressionTests
{
    private static readonly MapTileFeature _feature = new(1, MapGeometryType.Point, [], []);

    /// <summary>Empty, repeated, multicharacter and non-overlapping delimiters follow pinned string split semantics.</summary>
    /// <param name="json">Expression.</param>
    /// <param name="expected">Expected substrings.</param>
    [Theory]
    [InlineData("""["split","a;;b;",";"]""", new[] { "a", "", "b", "" })]
    [InlineData("""["split","",";"]""", new[] { "" })]
    [InlineData("""["split","",""]""", new string[0])]
    [InlineData("""["split","aaaaa","aa"]""", new[] { "", "", "a" })]
    [InlineData("""["split","a.b.c","."]""", new[] { "a", "b", "c" })]
    [InlineData("""["split","東京・京都","・"]""", new[] { "東京", "京都" })]
    [InlineData("""["split","ab","longer"]""", new[] { "ab" })]
    [InlineData("""["split","abc",""]""", new[] { "a", "b", "c" })]
    public void SplitValues(string json, string[] expected)
    {
        IReadOnlyList<object?> values = Assert.IsAssignableFrom<IReadOnlyList<object?>>(MapStyleExpression.Parse(json).Evaluate(_feature, 0));
        Assert.Equal(expected, values.Cast<string>());
        Assert.Throws<NotSupportedException>(() => ((IList<object?>)values).Add("changed"));
    }

    /// <summary>Joined strings include empty elements, exact separators and lazy conditional composition.</summary>
    /// <param name="json">Expression.</param>
    /// <param name="expected">Expected text.</param>
    [Theory]
    [InlineData("""["join",["literal",[]],";"]""", "")]
    [InlineData("""["join",["literal",["a"]],";"]""", "a")]
    [InlineData("""["join",["literal",["a","","b",""]],"::"]""", "a::::b::")]
    [InlineData("""["join",["split","東京;京都",";"],"・"]""", "東京・京都")]
    [InlineData("""["join",["split","a.b.c","."],""]""", "abc")]
    [InlineData("""["case",true,["join",["split","a;b",";"],"/"],["join",["literal",[1]],";"]]""", "a/b")]
    public void JoinValues(string json, string expected)
        => Assert.Equal(expected, MapStyleExpression.Parse(json).Evaluate(_feature, 0));

    /// <summary>Runtime values are typed strictly; no null/number/nested-array element conversion occurs.</summary>
    /// <param name="json">Invalid expression.</param>
    [Theory]
    [InlineData("""["split",1,";"]""")]
    [InlineData("""["split","a",null]""")]
    [InlineData("""["join","a",";"]""")]
    [InlineData("""["join",["literal",[1]],";"]""")]
    [InlineData("""["join",["literal",[null]],";"]""")]
    [InlineData("""["join",["literal",[["a"]]],";"]""")]
    [InlineData("""["join",["literal",[true]],";"]""")]
    [InlineData("""["join",["literal",["a"]],false]""")]
    public void RuntimeTypes(string json)
        => Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse(json).Evaluate(_feature, 0));

    /// <summary>Both operators have exactly two expression arguments.</summary>
    /// <param name="json">Invalid syntax.</param>
    [Theory]
    [InlineData("""["split","a"]""")]
    [InlineData("""["split","a","b",1]""")]
    [InlineData("""["join",["literal",[]]]""")]
    [InlineData("""["join",["literal",[]],";",1]""")]
    public void Syntax(string json)
        => Assert.Throws<NotSupportedException>(() => MapStyleExpression.Parse(json));

    /// <summary>Empty separator splits code units, not Unicode scalars, and roundtrips lone surrogates.</summary>
    [Fact]
    public void Utf16Units()
    {
        string text = "x\uD83D\uDE00\uD800y";
        MapTileFeature feature = _feature with { Attributes = [new("name", text)] };
        var split = MapStyleExpression.Parse("""["split",["get","name"],""]""");
        IReadOnlyList<object?> values = Assert.IsAssignableFrom<IReadOnlyList<object?>>(split.Evaluate(feature, 0));
        Assert.Equal(text.Select(unit => unit.ToString()), values.Cast<string>());
        Assert.Equal(text, MapStyleExpression.Parse("""["join",["split",["get","name"],""],""]""").Evaluate(feature, 0));
    }

    /// <summary>Array count, output length and repeated collection traversal reject within existing shared execution limits.</summary>
    [Fact]
    public void Capacities()
    {
        MapTileFeature feature = _feature with { Attributes = [new("name", new string('a', 4096)), new("separator", new string('b', 8193))] };
        Assert.Equal(4096, Assert.IsAssignableFrom<IReadOnlyList<object?>>(MapStyleExpression.Parse("""["split",["get","name"],""]""").Evaluate(feature, 0)).Count);
        MapTileFeature oversized = _feature with { Attributes = [new("name", new string('a', 4097))] };
        Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse("""["split",["get","name"],""]""").Evaluate(oversized, 0));
        Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse("""["split",["get","name"],"a"]""").Evaluate(feature, 0));
        Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse("""["join",["literal",["a","b","c"]],["get","separator"]]""").Evaluate(feature, 0));
        Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse("""["join",["split",["get","name"],""],""]""").Evaluate(feature, 0));
        string scan = "[\"==\",[\"length\",[\"join\",[\"split\",[\"get\",\"name\"],\"z\"],\"\"]],4096]";
        string repeated = "[\"all\"," + string.Join(",", Enumerable.Repeat(scan, 20)) + "]";
        InvalidOperationException capacity = Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse(repeated).Evaluate(feature, 0));
        Assert.Contains("scratch", capacity.Message, StringComparison.Ordinal);
        MapTileFeature boundary = _feature with { Attributes = [new("name", new string('a', 16384))] };
        Assert.Equal(16384, Assert.IsType<string>(MapStyleExpression.Parse("""["join",["split",["get","name"],";"],""]""").Evaluate(boundary, 0)).Length);
    }

    /// <summary>Image typing recognizes array and string outputs without bypassing explicit image conversion.</summary>
    [Fact]
    public void ImageSelectorComposition()
    {
        MapStyleExpression selector = MapStyleExpression.ParseImageSelector("""["coalesce",["image",["join",["split","Road;",";"],""]],["image","Other"]]""").WithAvailableImages(["Road"]);
        Assert.Equal("Road", Assert.IsType<MapStyleResolvedImage>(selector.Evaluate(_feature, 0)).Name);
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.ParseImageSelector("""["image",["split","Road;",";"]]"""));
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.ParseImageSelector("""["image",["join","Road",";"]]"""));
    }
}
