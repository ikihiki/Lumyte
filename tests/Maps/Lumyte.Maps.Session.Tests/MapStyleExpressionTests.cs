using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Bounded feature/zoom expression evaluation independent of JSON lifetime.</summary>
public sealed class MapStyleExpressionTests
{
    private static readonly MapTileFeature _feature = new(42, MapGeometryType.Point, [], [new("kind", "park"), new("rank", 2L)]);

    /// <summary>Array assertions enforce all element types and exact optional lengths with lazy fallbacks.</summary>
    /// <param name="json">Assertion expression.</param>
    /// <param name="count">Expected array size.</param>
    [Theory]
    [InlineData("""["array",["literal",[1,"x",null]]]""", 3)]
    [InlineData("""["array","number",["literal",[1,2]]]""", 2)]
    [InlineData("""["array","number",0,["literal",[]]]""", 0)]
    [InlineData("""["array","string",null,["literal",["a","b"]]]""", 2)]
    [InlineData("""["array","boolean",2,["literal",[true,false]]]""", 2)]
    [InlineData("""["array","number",2,["literal",[1]],["literal",[2,3]]]""", 2)]
    [InlineData("""["array","number",null,["literal",[1,"x"]],["literal",[2]]]""", 1)]
    [InlineData("""["array","number",null,["literal",[2]],["/",1,0]]""", 1)]
    public void ArrayAssertions(string json, int count)
        => Assert.Equal(count, Assert.IsAssignableFrom<IReadOnlyList<object?>>(MapStyleExpression.Parse(json).Evaluate(_feature, 0)).Count);

    /// <summary>Invalid runtime array shape or elements do not coerce.</summary>
    /// <param name="json">Invalid expression.</param>
    [Theory]
    [InlineData("""["array",null]""")]
    [InlineData("""["array","number",["literal",[1,"2"]]]""")]
    [InlineData("""["array","boolean",["literal",[true,1]]]""")]
    [InlineData("""["array","string",["literal",["a",null]]]""")]
    [InlineData("""["array","number",1,["literal",[1,2]]]""")]
    public void ArrayAssertionTypeErrors(string json)
        => Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse(json).Evaluate(_feature, 0));

    /// <summary>Array type and length metadata must be bounded static literals.</summary>
    /// <param name="json">Invalid syntax.</param>
    [Theory]
    [InlineData("""["array"]""")]
    [InlineData("""["array","object",["literal",[]]]""")]
    [InlineData("""["array","number",-1,["literal",[]]]""")]
    [InlineData("""["array","number",1.5,["literal",[]]]""")]
    [InlineData("""["array","number",4097,["literal",[]]]""")]
    [InlineData("""["array","number",["zoom"],["literal",[]]]""")]
    public void ArrayAssertionSyntaxErrors(string json)
        => Assert.Throws<NotSupportedException>(() => MapStyleExpression.Parse(json));

    /// <summary>Repeated element scans share the same execution budget rather than hiding unbounded work.</summary>
    [Fact]
    public void ArrayAssertionBudget()
    {
        string items = string.Join(",", Enumerable.Repeat("0", 3000));
        string expression = "[\"let\",\"a\",[\"literal\",[" + items + "]],[\"all\",[\"to-boolean\",[\"array\",\"number\",[\"var\",\"a\"]]],[\"to-boolean\",[\"array\",\"number\",[\"var\",\"a\"]]],[\"to-boolean\",[\"array\",\"number\",[\"var\",\"a\"]]]]]";
        Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse(expression).Evaluate(_feature, 0));
    }

    /// <summary>Object lookups preserve null membership, nested values and immutable literal lifetime.</summary>
    [Fact]
    public void ObjectLookups()
    {
        Assert.Equal(3d, MapStyleExpression.Parse("""["get","x",["get","nested",["literal",{"nested":{"x":3}}]]]""").Evaluate(_feature, 0));
        Assert.Equal(true, MapStyleExpression.Parse("""["has","x",["literal",{"x":null}]]""").Evaluate(_feature, 0));
        Assert.Equal(false, MapStyleExpression.Parse("""["has","X",["literal",{"x":null}]]""").Evaluate(_feature, 0));
        Assert.Null(MapStyleExpression.Parse("""["get","missing",["literal",{}]]""").Evaluate(_feature, 0));
        Assert.Equal("object", MapStyleExpression.Parse("""["typeof",["object",null,["literal",{}]]]""").Evaluate(_feature, 0));
        Assert.True(MapStyleExpression.Parse("""["get","x",["literal",{"x":1}]]""").IsFeatureConstant);
        Assert.False(MapStyleExpression.Parse("""["get","x",["get","nested"]]""").IsFeatureConstant);
        object? result = MapStyleExpression.Parse("""["literal",{"x":1}]""").Evaluate(_feature, 0);
        IDictionary<string, object?> dictionary = Assert.IsAssignableFrom<IDictionary<string, object?>>(result);
        Assert.Throws<NotSupportedException>(() => dictionary.Add("y", 2d));
    }

    /// <summary>Wrong object sources and oversized nested literals fail explicitly.</summary>
    /// <param name="json">Invalid expression.</param>
    [Theory]
    [InlineData("""["get","x",null]""")]
    [InlineData("""["has","x",["literal",[]]]""")]
    [InlineData("""["get",1,["literal",{}]]""")]
    [InlineData("""["object",1,false]""")]
    public void ObjectTypeErrors(string json)
        => Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse(json).Evaluate(_feature, 0));

    /// <summary>The literal allocation budget counts nested containers and entries together.</summary>
    [Fact]
    public void NestedLiteralBudget()
    {
        string values = string.Join(",", Enumerable.Repeat("0", 2100));
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.Parse("[\"literal\",[[ " + values + "],[" + values + "]]]"));
    }

    /// <summary>Explicit boolean conversion follows scalar truthiness without numeric string coercion.</summary>
    /// <param name="value">JSON expression input.</param>
    /// <param name="expected">Expected boolean.</param>
    [Theory]
    [InlineData("null", false)]
    [InlineData("false", false)]
    [InlineData("true", true)]
    [InlineData("0", false)]
    [InlineData("-0.0", false)]
    [InlineData("-2", true)]
    [InlineData("\"\"", false)]
    [InlineData("\"0\"", true)]
    [InlineData("\"false\"", true)]
    [InlineData("[\"literal\",[]]", true)]
    public void ExplicitBoolean(string value, bool expected)
        => Assert.Equal(expected, MapStyleExpression.Parse("[\"to-boolean\"," + value + "]").Evaluate(_feature, 0));

    /// <summary>Color channels remain straight alpha and compose with existing array operations.</summary>
    [Fact]
    public void ExplicitColorChannels()
    {
        object? result = MapStyleExpression.Parse("""["to-rgba",["rgba",255,128,0,0.25]]""").Evaluate(_feature, 0);
        IReadOnlyList<object?> channels = Assert.IsAssignableFrom<IReadOnlyList<object?>>(result);
        Assert.Equal(255d, channels[0]);
        Assert.InRange(Assert.IsType<double>(channels[1]), 127.99999, 128.00001);
        Assert.Equal(0d, channels[2]);
        Assert.Equal(0.25d, channels[3]);
        Assert.Equal(4d, MapStyleExpression.Parse("""["length",["to-rgba",["to-color","red"]]]""").Evaluate(_feature, 0));
        Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse("""["to-rgba","not-a-color"]""").Evaluate(_feature, 0));
        Assert.Equal(true, MapStyleExpression.Parse("""["to-boolean",["to-color","transparent"]]""").Evaluate(_feature, 0));
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.Parse("""["to-boolean",0,1]"""));
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.Parse("""["to-rgba"]"""));
    }

    /// <summary>CIELAB and HCL outputs are bounded straight-alpha colors, including clamped and single-stop outputs.</summary>
    /// <param name="op">Perceptual color interpolation operator.</param>
    [Theory]
    [InlineData("interpolate-lab")]
    [InlineData("interpolate-hcl")]
    [InlineData("interpolate-oklab")]
    [InlineData("interpolate-oklch")]
    public void PerceptualColorResults(string op)
    {
        string expression = "[\"" + op + "\",[\"linear\"],[\"zoom\"],0,\"red\",10,\"blue\"]";
        SRgba<float> first = Assert.IsType<SRgba<float>>(MapStyleExpression.Parse(expression).Evaluate(_feature, -1));
        Assert.Equal(new SRgba<float>(1, 0, 0, 1), first);
        SRgba<float> last = Assert.IsType<SRgba<float>>(MapStyleExpression.Parse(expression).Evaluate(_feature, 11));
        Assert.Equal(new SRgba<float>(0, 0, 1, 1), last);
        SRgba<float> midpoint = Assert.IsType<SRgba<float>>(MapStyleExpression.Parse(expression).Evaluate(_feature, 5));
        Assert.InRange(midpoint.R, 0, 1);
        Assert.InRange(midpoint.G, 0, 1);
        Assert.InRange(midpoint.B, 0, 1);
        string single = "[\"" + op + "\",[\"linear\"],[\"get\",\"missing\"],0,\"red\"]";
        Assert.Equal(first, Assert.IsType<SRgba<float>>(MapStyleExpression.Parse(single).Evaluate(_feature, 5)));
        string invalid = "[\"" + op + "\",[\"linear\"],0.5,0,1,1,2]";
        Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse(invalid).Evaluate(_feature, 5));
    }

    /// <summary>OKLab/OKLCH premultiply interpolation components by alpha and remain finite when alpha vanishes.</summary>
    /// <param name="op">OK color-space interpolation operator.</param>
    [Theory]
    [InlineData("interpolate-oklab")]
    [InlineData("interpolate-oklch")]
    public void OkColorAlpha(string op)
    {
        string invisible = "[\"" + op + "\",[\"linear\"],0.5,0,[\"rgba\",255,0,0,0],1,[\"rgba\",0,0,255,0]]";
        Assert.Equal(default, Assert.IsType<SRgba<float>>(MapStyleExpression.Parse(invisible).Evaluate(_feature, 0)));
        string mixed = "[\"" + op + "\",[\"linear\"],0.5,0,[\"rgba\",255,0,0,0],1,[\"rgba\",0,0,255,1]]";
        SRgba<float> result = Assert.IsType<SRgba<float>>(MapStyleExpression.Parse(mixed).Evaluate(_feature, 0));
        Assert.Equal(0.5f, result.A);
        Assert.InRange(result.R, 0, 1);
        Assert.InRange(result.G, 0, 1);
        Assert.InRange(result.B, 0, 1);
        if (op == "interpolate-oklab")
        {
            Assert.InRange(result.R, 0, 0.00001f);
            Assert.InRange(result.B, 0.99999f, 1);
        }
    }

    /// <summary>Single-stop interpolation does not evaluate an unused missing or failing input.</summary>
    [Fact]
    public void SingleStopInputIsLazy()
    {
        Assert.Equal(23d, MapStyleExpression.Parse("""["interpolate",["linear"],["get","missing"],0,23]""").Evaluate(_feature, 0));
        Assert.Equal(23d, MapStyleExpression.Parse("""["interpolate",["linear"],["/",1,0],0,23]""").Evaluate(_feature, 0));
    }

    /// <summary>Bezier interpolation reuses the bounded Mathematics inverse-x solver with exact endpoints and interval scaling.</summary>
    /// <param name="input">Interpolation input.</param>
    /// <param name="expected">Analytically known output.</param>
    [Theory]
    [InlineData(-1, 10)]
    [InlineData(0, 10)]
    [InlineData(0.125, 17)]
    [InlineData(1, 18)]
    [InlineData(2, 18)]
    public void CubicBezierResults(double input, double expected)
    {
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], [new("input", input)]);
        Assert.Equal(expected, Assert.IsType<double>(MapStyleExpression.Parse("""["interpolate",["cubic-bezier",0,1,0,1],["get","input"],0,10,1,18]""").Evaluate(feature, 0)), 12);
    }

    /// <summary>Colors, numeric arrays, non-unit intervals and lazy stop branches use the same timing curve.</summary>
    [Fact]
    public void CubicBezierOutputTypes()
    {
        SRgba<float> color = Assert.IsType<SRgba<float>>(MapStyleExpression.Parse("""["interpolate",["cubic-bezier",0,1,0,1],0.125,0,["rgba",255,0,0,0.25],1,["rgba",0,0,255,0.75]]""").Evaluate(_feature, 0));
        Assert.Equal(0.125f, color.R);
        Assert.Equal(0.875f, color.B);
        Assert.Equal(0.6875f, color.A);
        IReadOnlyList<object?> values = Assert.IsAssignableFrom<IReadOnlyList<object?>>(MapStyleExpression.Parse("""["interpolate",["cubic-bezier",0,1,0,1],2,0,["literal",[0,10]],16,["literal",[8,2]]]""").Evaluate(_feature, 0));
        Assert.Equal(new object?[] { 7d, 3d }, values);
        Assert.Throws<NotSupportedException>(() => ((IList<object?>)values)[0] = 1);
        Assert.Equal(7d, MapStyleExpression.Parse("""["interpolate",["cubic-bezier",0,1,0,1],-1,0,7,1,["/",1,0]]""").Evaluate(_feature, 0));
    }

    /// <summary>Single-stop functions are constant and zero-base exponentials retain their discontinuity.</summary>
    [Fact]
    public void DegenerateInterpolation()
    {
        foreach (double input in new[] { -1d, 0d, 1d, 5d })
        {
            var feature = new MapTileFeature(1, MapGeometryType.Point, [], [new("input", input)]);
            Assert.Equal(23d, MapStyleExpression.Parse("""["interpolate",["linear"],["get","input"],0,23]""").Evaluate(feature, 0));
        }

        Assert.Equal(0d, MapStyleExpression.Parse("""["interpolate",["exponential",0],0,0,0,10,1]""").Evaluate(_feature, 0));
        Assert.Equal(1d, MapStyleExpression.Parse("""["interpolate",["exponential",0],0.1,0,0,10,1]""").Evaluate(_feature, 0));
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.Parse("""["interpolate",["linear"],0]"""));
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.Parse("""["interpolate",["cubic-bezier",0,0,1,1],0,1,3,1,4]"""));
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.Parse("""["interpolate",["cubic-bezier",0,0,1,1],0,1,3,0,4]"""));
    }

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

    /// <summary>Search supports ordinal strings, typed arrays and explicit starting offsets.</summary>
    /// <param name="json">Search expression.</param>
    /// <param name="expected">Expected offset.</param>
    [Theory]
    [InlineData("""["index-of","a","banana"]""", 1)]
    [InlineData("""["index-of","a","banana",2]""", 3)]
    [InlineData("""["index-of","B","A😀B"]""", 2)]
    [InlineData("""["index-of","B","A😀B",2]""", 2)]
    [InlineData("""["index-of","B","A😀B",3]""", -1)]
    [InlineData("""["index-of","B","A😀B",99]""", -1)]
    [InlineData("""["index-of","x","abc"]""", -1)]
    [InlineData("""["index-of",2,["literal",[1,"2",2,2]],3]""", 3)]
    [InlineData("""["index-of",2,["literal",["2"]]]""", -1)]
    [InlineData("""["index-of",["get","kind"],["literal",["road","park"]]]""", 1)]
    [InlineData("""["index-of","a","abc",99]""", -1)]
    [InlineData("""["index-of","a","abc",-1]""", 0)]
    [InlineData("""["index-of","a","abc",0.5]""", 0)]
    [InlineData("""["index-of",2,"a2b"]""", 1)]
    [InlineData("""["index-of",2,["literal",[2,1,2]],-1]""", 2)]
    public void SequenceSearch(string json, double expected)
        => Assert.Equal(expected, MapStyleExpression.Parse(json).Evaluate(_feature, 0));

    /// <summary>Search and membership reject invalid types and offsets instead of silently reporting no match.</summary>
    /// <param name="json">Invalid expression.</param>
    [Theory]
    [InlineData("""["index-of","a",1]""")]
    public void SequenceSearchErrors(string json)
        => Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse(json).Evaluate(_feature, 0));

    /// <summary>Inactive search errors stay lazy and arities are checked when parsing.</summary>
    [Fact]
    public void SequenceSearchValidation()
    {
        Assert.Equal(7d, MapStyleExpression.Parse("""["case",true,7,["index-of",1,"abc"]]""").Evaluate(_feature, 0));
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.Parse("""["index-of","a"]"""));
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.Parse("""["index-of","a","abc",0,1]"""));
        Assert.True(Assert.IsType<bool>(MapStyleExpression.Parse("""["in",2,["literal",["2",2]]]""").Evaluate(_feature, 0)));
    }

    /// <summary>Fractional array lookup interpolates bounded numeric samples without scratch arrays.</summary>
    /// <param name="index">Lookup position.</param>
    /// <param name="expected">Interpolated value.</param>
    [Theory]
    [InlineData(0, 10)]
    [InlineData(0.25, 15)]
    [InlineData(1, 30)]
    [InlineData(1.5, 25)]
    [InlineData(2, 20)]
    public void InterpolatedArrayLookup(double index, double expected)
    {
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], [new("index", index)]);
        Assert.Equal(expected, MapStyleExpression.Parse("""["at-interpolated",["get","index"],["literal",[10,30,20]]]""").Evaluate(feature, 0));
    }

    /// <summary>Invalid positions and nonnumeric samples fail explicitly, while inactive branches stay lazy.</summary>
    /// <param name="json">Invalid lookup.</param>
    [Theory]
    [InlineData("""["at-interpolated",-0.1,["literal",[1,2]]]""")]
    [InlineData("""["at-interpolated",1.1,["literal",[1,2]]]""")]
    [InlineData("""["at-interpolated",0,["literal",[]]]""")]
    [InlineData("""["at-interpolated",0,["literal",["x"]]]""")]
    [InlineData("""["at-interpolated",0.5,["literal",[1,"x"]]]""")]
    [InlineData("""["at-interpolated","0",["literal",[1]]]""")]
    public void InterpolatedArrayErrors(string json)
    {
        Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse(json).Evaluate(_feature, 0));
        Assert.Equal(7d, MapStyleExpression.Parse("""["case",true,7,["at-interpolated",0,["literal",[]]]]""").Evaluate(_feature, 0));
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.Parse("""["at-interpolated",0]"""));
    }

    /// <summary>Mathematical constants and inverse functions compose with bounded arithmetic.</summary>
    /// <param name="json">Numeric expression.</param>
    /// <param name="expected">Expected result.</param>
    [Theory]
    [InlineData("""["ln",["e"]]""", 1)]
    [InlineData("""["cos",["pi"]]""", -1)]
    [InlineData("""["/",["ln2"],["ln",2]]""", 1)]
    [InlineData("""["log10",1000]""", 3)]
    [InlineData("""["asin",1]""", Math.PI / 2)]
    [InlineData("""["acos",-1]""", Math.PI)]
    [InlineData("""["atan",1]""", Math.PI / 4)]
    public void MathematicalExpressions(string json, double expected)
        => Assert.Equal(expected, Assert.IsType<double>(MapStyleExpression.Parse(json).Evaluate(_feature, 0)), 12);

    /// <summary>Domain errors stay explicit and invalid arities fail at import.</summary>
    [Fact]
    public void MathematicalErrors()
    {
        foreach (string json in new[] { """["asin",2]""", """["acos",-2]""", """["log10",0]""", """["log10",-1]""" })
        {
            Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse(json).Evaluate(_feature, 0));
        }

        foreach (string json in new[] { """["pi",1]""", """["e",1]""", """["ln2",1]""", """["atan",1,2]""", """["log10"]""" })
        {
            Assert.Throws<NotSupportedException>(() => MapStyleExpression.Parse(json));
        }

        Assert.Equal(1d, MapStyleExpression.Parse("""["case",true,1,["asin",2]]""").Evaluate(_feature, 0));
    }

    /// <summary>Slice follows code-point string indexing and clamped, truncated relative bounds.</summary>
    /// <param name="json">Slice expression.</param>
    /// <param name="expected">Expected string.</param>
    [Theory]
    [InlineData("""["slice","A😀BC",1,3]""", "😀B")]
    [InlineData("""["slice","A😀BC",-2]""", "BC")]
    [InlineData("""["slice","abcd",1.9,3.9]""", "bc")]
    [InlineData("""["slice","abcd",-99,99]""", "abcd")]
    [InlineData("""["slice","abcd",3,1]""", "")]
    [InlineData("""["slice","abcd",1e100]""", "")]
    public void StringSlices(string json, string expected)
        => Assert.Equal(expected, MapStyleExpression.Parse(json).Evaluate(_feature, 5));

    /// <summary>Array slices are immutable and length counts Unicode code points.</summary>
    [Fact]
    public void CollectionExpressions()
    {
        object? result = MapStyleExpression.Parse("""["slice",["literal",[1,2,3,4]],-3,-1]""").Evaluate(_feature, 0);
        IReadOnlyList<object?> array = Assert.IsAssignableFrom<IReadOnlyList<object?>>(result);
        Assert.Equal(new object?[] { 2d, 3d }, array);
        Assert.Throws<NotSupportedException>(() => ((IList<object?>)array)[0] = 99d);
        Assert.Equal(3d, MapStyleExpression.Parse("""["length","A😀B"]""").Evaluate(_feature, 0));
        Assert.Equal(2d, MapStyleExpression.Parse("""["at",1,["literal",[1,2]]]""").Evaluate(_feature, 0));
        Assert.Equal("ok", MapStyleExpression.Parse("""["case",true,"ok",["slice",42,0]]""").Evaluate(_feature, 0));
    }

    /// <summary>Invalid collection inputs and fractional array indexes fail explicitly.</summary>
    /// <param name="json">Invalid expression.</param>
    [Theory]
    [InlineData("""["at",0.5,["literal",[1,2]]]""")]
    [InlineData("""["at",-1,["literal",[1,2]]]""")]
    [InlineData("""["at",2,["literal",[1,2]]]""")]
    [InlineData("""["at",0,"abc"]""")]
    [InlineData("""["slice",42,0]""")]
    [InlineData("""["slice","abc","0"]""")]
    public void InvalidCollectionExpressions(string json)
        => Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse(json).Evaluate(_feature, 0));

    /// <summary>Feature strings preserve unpaired UTF-16 units without Rune replacement or scratch arrays.</summary>
    [Fact]
    public void SlicePreservesUnpairedSurrogates()
    {
        string input = "A" + (char)0xd800 + "😀" + (char)0xdc00 + "Z";
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], [new("value", input)]);
        Assert.Equal(5d, MapStyleExpression.Parse("""["length",["get","value"]]""").Evaluate(feature, 0));
        Assert.Equal(input.Substring(1, 4), MapStyleExpression.Parse("""["slice",["get","value"],1,4]""").Evaluate(feature, 0));
        Assert.Equal(input.Substring(4, 1), MapStyleExpression.Parse("""["slice",["get","value"],-2,-1]""").Evaluate(feature, 0));
        Assert.Equal(input, MapStyleExpression.Parse("""["slice",["get","value"],0]""").Evaluate(feature, 0));
    }

    /// <summary>Maximum bounded strings can be sliced without per-codepoint temporary storage.</summary>
    [Fact]
    public void SliceMaximumString()
    {
        string input = new('x', 16384);
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], [new("value", input)]);
        Assert.Equal(input[1..^1], MapStyleExpression.Parse("""["slice",["get","value"],1,-1]""").Evaluate(feature, 0));
        Assert.Equal(string.Empty, MapStyleExpression.Parse("""["slice",["get","value"],16384]""").Evaluate(feature, 0));
    }

    /// <summary>Unused branches are not evaluated and numeric equality spans MVT numeric types.</summary>
    [Fact]
    public void LazyBranches()
    {
        Assert.Equal(true, MapStyleExpression.Parse("""["any",["==",["get","rank"],2],["==",["/",1,0],0]]""").Evaluate(_feature, 5));
        Assert.Equal("PARK42", MapStyleExpression.Parse("""["concat",["upcase",["get","kind"]],["to-string",["id"]]]""").Evaluate(_feature, 5));
    }

    /// <summary>Step skips unselected outputs even when their properties are missing.</summary>
    [Fact]
    public void StepSelectsBeforeEvaluation()
    {
        var expression = MapStyleExpression.Parse("""["step",["zoom"],["number",["get","missing"]],2,["/",1,0],4,3]""");
        Assert.Equal(3d, expression.Evaluate(_feature, 5));
    }

    /// <summary>Double equality works beyond the decimal range and at small magnitudes.</summary>
    [Fact]
    public void NumericEqualityUsesExpressionRange()
    {
        Assert.Equal(true, MapStyleExpression.Parse("""["==",1e100,1e100]""").Evaluate(_feature, 5));
        Assert.Equal(false, MapStyleExpression.Parse("""["==",1e-100,0]""").Evaluate(_feature, 5));
    }

    /// <summary>Interpolation accepts a CSS color and an evaluated color in the same segment.</summary>
    [Fact]
    public void InterpolatesMixedColorEndpoints()
    {
        var expression = MapStyleExpression.Parse("""["interpolate",["linear"],["zoom"],0,"#000000",10,["rgb",255,255,255]]""");
        Assert.Equal(0.5f, Assert.IsType<SRgba<float>>(expression.Evaluate(_feature, 5)).R);
    }

    /// <summary>Concatenation uses style conversions for booleans and structured values.</summary>
    [Fact]
    public void ConcatUsesStyleStrings()
    {
        var expression = MapStyleExpression.Parse("""["concat","bridge-",true,["literal",[1,false]],["literal",{"x":2}]]""");
        Assert.Equal("""bridge-true[1,false]{"x":2}""", expression.Evaluate(_feature, 5));
    }

    /// <summary>Repeated variable expansion is bounded independently of compiled syntax size.</summary>
    [Fact]
    public void EvaluationBudgetBoundsVariableExpansion()
    {
        var bindings = new List<string> { "\"x0\",1" };
        for (int i = 1; i <= 15; i++)
        {
            bindings.Add($"\"x{i}\", [\"+\",[\"var\",\"x{i - 1}\"],[\"var\",\"x{i - 1}\"]]");
        }

        string json = "[\"let\"," + string.Join(",", bindings) + ",[\"var\",\"x15\"]]";
        var expression = MapStyleExpression.Parse(json);
        Assert.Throws<InvalidOperationException>(() => expression.Evaluate(_feature, 5));
        Assert.Throws<InvalidOperationException>(() => expression.Evaluate(_feature, 5));
    }

    /// <summary>Feature strings cannot bypass result limits through property access.</summary>
    [Fact]
    public void FeatureStringResultsAreBounded()
    {
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], [new("large", new string('a', 16385))]);
        Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse("""["get","large"]""").Evaluate(feature, 0));
        Assert.Equal("park", MapStyleExpression.Parse("""["get","kind"]""").Evaluate(_feature, 0));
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
