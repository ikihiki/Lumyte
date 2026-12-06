using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Short-unit locale matrix matches pinned symbols and spacing.</summary>
public sealed class MapStyleUnitTests
{
    /// <summary>Explicit short-unit profiles preserve numeric formatting and suffixes.</summary>
    /// <param name="json">Expression.</param>
    /// <param name="expected">Expected text.</param>
    [Theory]
    [InlineData("""["number-format",12.5,{"locale":"en-US","unit":"meter"}]""", "12.5 m")]
    [InlineData("""["number-format",12.5,{"locale":"en-US","unit":"kilometer"}]""", "12.5 km")]
    [InlineData("""["number-format",12.5,{"locale":"en-US","unit":"meter-per-second"}]""", "12.5 m/s")]
    [InlineData("""["number-format",12.5,{"locale":"en-US","unit":"kilometer-per-hour"}]""", "12.5 km/h")]
    [InlineData("""["number-format",12.5,{"locale":"en-US","unit":"celsius"}]""", "12.5°C")]
    [InlineData("""["number-format",12.5,{"locale":"en-US","unit":"percent"}]""", "12.5%")]
    [InlineData("""["number-format",12.5,{"locale":"de-DE","unit":"meter"}]""", "12,5 m")]
    [InlineData("""["number-format",12.5,{"locale":"de-DE","unit":"kilometer"}]""", "12,5 km")]
    [InlineData("""["number-format",12.5,{"locale":"de-DE","unit":"meter-per-second"}]""", "12,5 m/s")]
    [InlineData("""["number-format",12.5,{"locale":"de-DE","unit":"kilometer-per-hour"}]""", "12,5 km/h")]
    [InlineData("""["number-format",12.5,{"locale":"de-DE","unit":"celsius"}]""", "12,5 °C")]
    [InlineData("""["number-format",12.5,{"locale":"de-DE","unit":"percent"}]""", "12,5 %")]
    [InlineData("""["number-format",12.5,{"locale":"fr-FR","unit":"meter"}]""", "12,5 m")]
    [InlineData("""["number-format",12.5,{"locale":"fr-FR","unit":"kilometer"}]""", "12,5 km")]
    [InlineData("""["number-format",12.5,{"locale":"fr-FR","unit":"meter-per-second"}]""", "12,5 m/s")]
    [InlineData("""["number-format",12.5,{"locale":"fr-FR","unit":"kilometer-per-hour"}]""", "12,5 km/h")]
    [InlineData("""["number-format",12.5,{"locale":"fr-FR","unit":"celsius"}]""", "12,5 °C")]
    [InlineData("""["number-format",12.5,{"locale":"fr-FR","unit":"percent"}]""", "12,5 %")]
    [InlineData("""["number-format",12.5,{"locale":"ja-JP","unit":"meter"}]""", "12.5 m")]
    [InlineData("""["number-format",12.5,{"locale":"ja-JP","unit":"kilometer"}]""", "12.5 km")]
    [InlineData("""["number-format",12.5,{"locale":"ja-JP","unit":"meter-per-second"}]""", "12.5 m/s")]
    [InlineData("""["number-format",12.5,{"locale":"ja-JP","unit":"kilometer-per-hour"}]""", "12.5 km/h")]
    [InlineData("""["number-format",12.5,{"locale":"ja-JP","unit":"celsius"}]""", "12.5°C")]
    [InlineData("""["number-format",12.5,{"locale":"ja-JP","unit":"percent"}]""", "12.5%")]
    [InlineData("""["number-format",12.5,{"locale":"es-ES","unit":"meter"}]""", "12,5 m")]
    [InlineData("""["number-format",12.5,{"locale":"es-ES","unit":"kilometer"}]""", "12,5 km")]
    [InlineData("""["number-format",12.5,{"locale":"es-ES","unit":"meter-per-second"}]""", "12,5 m/s")]
    [InlineData("""["number-format",12.5,{"locale":"es-ES","unit":"kilometer-per-hour"}]""", "12,5 km/h")]
    [InlineData("""["number-format",12.5,{"locale":"es-ES","unit":"celsius"}]""", "12,5 °C")]
    [InlineData("""["number-format",12.5,{"locale":"es-ES","unit":"percent"}]""", "12,5 %")]
    [InlineData("""["number-format",12.5,{"locale":"it-IT","unit":"meter"}]""", "12,5 m")]
    [InlineData("""["number-format",12.5,{"locale":"it-IT","unit":"kilometer"}]""", "12,5 km")]
    [InlineData("""["number-format",12.5,{"locale":"it-IT","unit":"meter-per-second"}]""", "12,5 m/s")]
    [InlineData("""["number-format",12.5,{"locale":"it-IT","unit":"kilometer-per-hour"}]""", "12,5 km/h")]
    [InlineData("""["number-format",12.5,{"locale":"it-IT","unit":"celsius"}]""", "12,5 °C")]
    [InlineData("""["number-format",12.5,{"locale":"it-IT","unit":"percent"}]""", "12,5%")]
    [InlineData("""["number-format",12.5,{"locale":"pt-BR","unit":"meter"}]""", "12,5 m")]
    [InlineData("""["number-format",12.5,{"locale":"pt-BR","unit":"kilometer"}]""", "12,5 km")]
    [InlineData("""["number-format",12.5,{"locale":"pt-BR","unit":"meter-per-second"}]""", "12,5 m/s")]
    [InlineData("""["number-format",12.5,{"locale":"pt-BR","unit":"kilometer-per-hour"}]""", "12,5 km/h")]
    [InlineData("""["number-format",12.5,{"locale":"pt-BR","unit":"celsius"}]""", "12,5 °C")]
    [InlineData("""["number-format",12.5,{"locale":"pt-BR","unit":"percent"}]""", "12,5%")]
    [InlineData("""["number-format",12.5,{"locale":"hi-IN","unit":"meter"}]""", "12.5 मी")]
    [InlineData("""["number-format",12.5,{"locale":"hi-IN","unit":"kilometer"}]""", "12.5 कि॰मी॰")]
    [InlineData("""["number-format",12.5,{"locale":"hi-IN","unit":"meter-per-second"}]""", "12.5 मी॰/से॰")]
    [InlineData("""["number-format",12.5,{"locale":"hi-IN","unit":"kilometer-per-hour"}]""", "12.5 कि॰मी॰/घं॰")]
    [InlineData("""["number-format",12.5,{"locale":"hi-IN","unit":"celsius"}]""", "12.5°से॰")]
    [InlineData("""["number-format",12.5,{"locale":"hi-IN","unit":"percent"}]""", "12.5%")]
    [InlineData("""["number-format",12.5,{"locale":"en-IN","unit":"meter"}]""", "12.5 m")]
    [InlineData("""["number-format",12.5,{"locale":"en-IN","unit":"kilometer"}]""", "12.5 km")]
    [InlineData("""["number-format",12.5,{"locale":"en-IN","unit":"meter-per-second"}]""", "12.5 m/s")]
    [InlineData("""["number-format",12.5,{"locale":"en-IN","unit":"kilometer-per-hour"}]""", "12.5 kph")]
    [InlineData("""["number-format",12.5,{"locale":"en-IN","unit":"celsius"}]""", "12.5°C")]
    [InlineData("""["number-format",12.5,{"locale":"en-IN","unit":"percent"}]""", "12.5%")]
    public void Profiles(string json, string expected)
        => Assert.Equal(expected, MapStyleExpression.Parse(json).Evaluate(new(1, MapGeometryType.Point, [], []), 0));

    /// <summary>Invalid unit identifiers/types reject instead of producing invented abbreviations.</summary>
    /// <param name="unit">Invalid unit expression.</param>
    [Theory]
    [InlineData("\"week\"")]
    [InlineData("\"Meter\"")]
    [InlineData("1")]
    [InlineData("[\"literal\",null]")]
    public void InvalidUnit(string unit)
        => Assert.Throws<InvalidOperationException>(() => MapStyleExpression.Parse("[\"number-format\",12,{\"unit\":" + unit + "}]").Evaluate(new(1, MapGeometryType.Point, [], []), 0));
}
