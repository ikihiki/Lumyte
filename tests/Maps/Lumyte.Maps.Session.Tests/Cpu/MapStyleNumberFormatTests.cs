using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Deterministic decimal formatting and option expressions share bounded text preparation and rendering semantics.</summary>
public sealed class MapStyleNumberFormatTests
{
    private static readonly MapTileFeature _feature = new(1, MapGeometryType.Point, [], [new("locale", "de-DE"), new("digits", 2)]);

    /// <summary>Grouping, decimal half rounding, scientific magnitudes and locale profiles match pinned examples.</summary>
    /// <param name="json">Formatting expression.</param>
    /// <param name="expected">Expected text.</param>
    [Theory]
    [InlineData("""["number-format",12345.6789,{}]""", "12,345.679")]
    [InlineData("""["number-format",12345.5,{"locale":"de-DE","min-fraction-digits":2}]""", "12.345,50")]
    [InlineData("""["number-format",12345.5,{"locale":"fr-FR"}]""", "12\u202f345,5")]
    [InlineData("""["number-format",12345.5,{"locale":"ja-JP"}]""", "12,345.5")]
    [InlineData("""["number-format",1.005,{"max-fraction-digits":2}]""", "1.01")]
    [InlineData("""["number-format",-2.675,{"max-fraction-digits":2}]""", "-2.68")]
    [InlineData("""["number-format",9.999,{"max-fraction-digits":2}]""", "10")]
    [InlineData("""["number-format",1e21,{}]""", "1,000,000,000,000,000,000,000")]
    [InlineData("""["number-format",1e-7,{}]""", "0")]
    [InlineData("""["number-format",-1e-7,{}]""", "-0")]
    [InlineData("""["number-format",0,{"min-fraction-digits":4}]""", "0.0000")]
    [InlineData("""["number-format",12.75,{"max-fraction-digits":0}]""", "12.75")]
    [InlineData("""["number-format",12.75,{"max-fraction-digits":["literal",0]}]""", "13")]
    [InlineData("""["number-format",12.5,{"locale":["get","locale"],"min-fraction-digits":["get","digits"]}]""", "12,50")]
    [InlineData("""["number-format",12.5,{"locale":["step",["zoom"],"en-US",1,"de-DE"]}]""", "12.5")]
    [InlineData("""["number-format",12345678.25,{"locale":"hi-IN"}]""", "1,23,45,678.25")]
    [InlineData("""["number-format",1234.5,{"locale":"es-ES"}]""", "1234,5")]
    [InlineData("""["number-format",12345.5,{"locale":"es-ES"}]""", "12.345,5")]
    [InlineData("""["number-format",1234.5,{"locale":"it-IT"}]""", "1234,5")]
    [InlineData("""["number-format",1234.5,{"locale":"pt-BR"}]""", "1.234,5")]
    [InlineData("""["number-format",12.56,{"max-fraction-digits":1.9}]""", "12.6")]
    [InlineData("""["number-format",12,{"min-fraction-digits":1.5}]""", "12.0")]
    public void DecimalValues(string json, string expected)
        => Assert.Equal(expected, MapStyleExpression.Parse(json).Evaluate(_feature, 0));

    /// <summary>Unsafe options, wrong types and unsupported profiles reject rather than silently changing formatting.</summary>
    /// <param name="json">Invalid runtime expression.</param>
    [Theory]
    [InlineData("""["number-format","12",{}]""")]
    [InlineData("""["number-format",12,{"locale":"zz-ZZ"}]""")]
    [InlineData("""["number-format",12,{"locale":2}]""")]
    [InlineData("""["number-format",12,{"min-fraction-digits":-1}]""")]
    [InlineData("""["number-format",12,{"max-fraction-digits":101}]""")]
    [InlineData("""["number-format",12,{"max-fraction-digits":-1.5}]""")]
    [InlineData("""["number-format",12,{"min-fraction-digits":3,"max-fraction-digits":2}]""")]
    public void RuntimeFailures(string json)
        => Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse(json).Evaluate(_feature, 0));

    /// <summary>Option objects are compiled as expression values, not retained as mutable objects or silently ignored unknown settings.</summary>
    /// <param name="json">Unsupported syntax/profile.</param>
    [Theory]
    [InlineData("""["number-format",12]""")]
    [InlineData("""["number-format",12,null]""")]
    [InlineData("""["number-format",12,[]]""")]
    [InlineData("""["number-format",12,{"currency":"CHF","unknown":true}]""")]
    [InlineData("""["number-format",12,{"currency":"USD","unit":"meter"}]""")]
    [InlineData("""["number-format",12,{"unknown":true}]""")]
    public void UnsupportedOptions(string json)
        => Assert.Throws<NotSupportedException>(() => MapStyleExpression.Parse(json));

    /// <summary>Finite scientific extremes do not overflow decimal conversion or expand without bounds.</summary>
    [Fact]
    public void ScientificMagnitudeBoundaries()
    {
        string expected = "100" + string.Concat(Enumerable.Repeat(",000", 102));
        Assert.Equal(expected, MapStyleExpression.Parse("""["number-format",1e308,{}]""").Evaluate(_feature, 0));
        Assert.Equal("1." + new string('0', 100), MapStyleExpression.Parse("""["number-format",1,{"min-fraction-digits":100}]""").Evaluate(_feature, 0));
        Assert.Equal("0", MapStyleExpression.Parse("""["number-format",5e-324,{}]""").Evaluate(_feature, 0));
    }

    /// <summary>Dynamic options participate in feature/progress/image analysis and cannot bypass expression budgets.</summary>
    [Fact]
    public void OptionAnalysisAndBudgets()
    {
        var dynamic = MapStyleExpression.Parse("""["number-format",12,{"locale":["get","locale"]}]""");
        Assert.False(dynamic.IsFeatureConstant);
        var constant = MapStyleExpression.Parse("""["number-format",12,{"locale":"en-US"}]""");
        Assert.True(constant.IsFeatureConstant);
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.ParseLineGradient("""["number-format",12,{"max-fraction-digits":["get","digits"]}]"""));
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.Parse("""["number-format",12,{"locale":["image","en-US"]}]"""));
        MapStyleExpression image = MapStyleExpression.ParseImageSelector("""["image",["number-format",12,{}]]""").WithAvailableImages(["12"]);
        Assert.True(Assert.IsType<MapStyleResolvedImage>(image.Evaluate(_feature, 0)).Available);
        MapStyleExpression omitted = MapStyleExpression.ParseImageSelector("""["image",["number-format",12.75,{"locale":null,"max-fraction-digits":0}]]""").WithAvailableImages(["12.75"]);
        Assert.True(Assert.IsType<MapStyleResolvedImage>(omitted.Evaluate(_feature, 0)).Available);
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.Parse("""["number-format",12,{"max-fraction-digits":["line-progress"]}]"""));
        const string Scan = """["==",["number-format",1,{}],"1"]""";
        string repeated = "[\"all\"," + string.Join(",", Enumerable.Repeat(Scan, 65)) + "]";
        Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse(repeated).Evaluate(_feature, 0));
        MapTileFeature negativeZero = _feature with { Attributes = [new("number", -0d)] };
        Assert.Equal("-0", MapStyleExpression.Parse("""["number-format",["get","number"],{}]""").Evaluate(negativeZero, 0));
    }
}
