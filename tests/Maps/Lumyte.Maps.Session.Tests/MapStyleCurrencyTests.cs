using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Pinned currency profiles preserve minor digits, spacing, signs and option defaults.</summary>
public sealed class MapStyleCurrencyTests
{
    /// <summary>Prepared currency-locale matrix matches pinned reference output.</summary>
    /// <param name="json">Expression.</param>
    /// <param name="expected">Expected formatted text.</param>
    [Theory]
    [InlineData("""["number-format",-1234.5,{"locale":"en-US","currency":"USD"}]""", "-$1,234.50")]
    [InlineData("""["number-format",-1234.5,{"locale":"en-US","currency":"EUR"}]""", "-€1,234.50")]
    [InlineData("""["number-format",-1234.5,{"locale":"en-US","currency":"GBP"}]""", "-£1,234.50")]
    [InlineData("""["number-format",-1234.5,{"locale":"en-US","currency":"JPY"}]""", "-¥1,235")]
    [InlineData("""["number-format",-1234.5,{"locale":"de-DE","currency":"USD"}]""", "-1.234,50 $")]
    [InlineData("""["number-format",-1234.5,{"locale":"de-DE","currency":"EUR"}]""", "-1.234,50 €")]
    [InlineData("""["number-format",-1234.5,{"locale":"de-DE","currency":"GBP"}]""", "-1.234,50 £")]
    [InlineData("""["number-format",-1234.5,{"locale":"de-DE","currency":"JPY"}]""", "-1.235 ¥")]
    [InlineData("""["number-format",-1234.5,{"locale":"fr-FR","currency":"USD"}]""", "-1 234,50 $US")]
    [InlineData("""["number-format",-1234.5,{"locale":"fr-FR","currency":"EUR"}]""", "-1 234,50 €")]
    [InlineData("""["number-format",-1234.5,{"locale":"fr-FR","currency":"GBP"}]""", "-1 234,50 £GB")]
    [InlineData("""["number-format",-1234.5,{"locale":"fr-FR","currency":"JPY"}]""", "-1 235 JPY")]
    [InlineData("""["number-format",-1234.5,{"locale":"ja-JP","currency":"USD"}]""", "-$1,234.50")]
    [InlineData("""["number-format",-1234.5,{"locale":"ja-JP","currency":"EUR"}]""", "-€1,234.50")]
    [InlineData("""["number-format",-1234.5,{"locale":"ja-JP","currency":"GBP"}]""", "-£1,234.50")]
    [InlineData("""["number-format",-1234.5,{"locale":"ja-JP","currency":"JPY"}]""", "-￥1,235")]
    [InlineData("""["number-format",-1234.5,{"locale":"es-ES","currency":"USD"}]""", "-1234,50 US$")]
    [InlineData("""["number-format",-1234.5,{"locale":"es-ES","currency":"EUR"}]""", "-1234,50 €")]
    [InlineData("""["number-format",-1234.5,{"locale":"es-ES","currency":"GBP"}]""", "-1234,50 GBP")]
    [InlineData("""["number-format",-1234.5,{"locale":"es-ES","currency":"JPY"}]""", "-1235 JPY")]
    [InlineData("""["number-format",-1234.5,{"locale":"it-IT","currency":"USD"}]""", "-1234,50 USD")]
    [InlineData("""["number-format",-1234.5,{"locale":"it-IT","currency":"EUR"}]""", "-1234,50 €")]
    [InlineData("""["number-format",-1234.5,{"locale":"it-IT","currency":"GBP"}]""", "-1234,50 £")]
    [InlineData("""["number-format",-1234.5,{"locale":"it-IT","currency":"JPY"}]""", "-1235 JPY")]
    [InlineData("""["number-format",-1234.5,{"locale":"pt-BR","currency":"USD"}]""", "-US$ 1.234,50")]
    [InlineData("""["number-format",-1234.5,{"locale":"pt-BR","currency":"EUR"}]""", "-€ 1.234,50")]
    [InlineData("""["number-format",-1234.5,{"locale":"pt-BR","currency":"GBP"}]""", "-£ 1.234,50")]
    [InlineData("""["number-format",-1234.5,{"locale":"pt-BR","currency":"JPY"}]""", "-JP¥ 1.235")]
    [InlineData("""["number-format",-1234.5,{"locale":"hi-IN","currency":"USD"}]""", "-$1,234.50")]
    [InlineData("""["number-format",-1234.5,{"locale":"hi-IN","currency":"EUR"}]""", "-€1,234.50")]
    [InlineData("""["number-format",-1234.5,{"locale":"hi-IN","currency":"GBP"}]""", "-£1,234.50")]
    [InlineData("""["number-format",-1234.5,{"locale":"hi-IN","currency":"JPY"}]""", "-JP¥1,235")]
    [InlineData("""["number-format",-1234.5,{"locale":"en-IN","currency":"USD"}]""", "-$1,234.50")]
    [InlineData("""["number-format",-1234.5,{"locale":"en-IN","currency":"EUR"}]""", "-€1,234.50")]
    [InlineData("""["number-format",-1234.5,{"locale":"en-IN","currency":"GBP"}]""", "-£1,234.50")]
    [InlineData("""["number-format",-1234.5,{"locale":"en-IN","currency":"JPY"}]""", "-JP¥1,235")]
    [InlineData("""["number-format",12.5,{"currency":"JPY","min-fraction-digits":2}]""", "¥12.50")]
    [InlineData("""["number-format",12.5,{"currency":"USD","max-fraction-digits":["literal",0]}]""", "$13")]
    [InlineData("""["number-format",12.5,{"currency":"usd"}]""", "$12.50")]
    [InlineData("""["number-format",12.5,{"currency":"USD","min-fraction-digits":3}]""", "$12.500")]
    public void Profiles(string json, string expected)
        => Assert.Equal(expected, MapStyleExpression.Parse(json).Evaluate(new(1, MapGeometryType.Point, [], []), 0));

    /// <summary>Unsupported codes, wrong types and malformed identifiers reject explicitly.</summary>
    /// <param name="code">Invalid currency expression value.</param>
    [Theory]
    [InlineData("\"CHF\"")]
    [InlineData("\"US\"")]
    [InlineData("\"123\"")]
    [InlineData("1")]
    public void InvalidCodes(string code)
        => Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse("[\"number-format\",12,{\"currency\":" + code + "}]").Evaluate(new(1, MapGeometryType.Point, [], []), 0));
}
