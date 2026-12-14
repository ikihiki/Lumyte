using System.Collections;
using System.Collections.Frozen;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Checks the complete CSS Color 4 palette against an independent standards fixture.</summary>
public sealed partial class CssColorsTests
{
    /// <summary>Every keyword has the exact standard RGB code and opaque alpha.</summary>
    [Fact]
    public void CompletePaletteMatchesIndependentStandardFixture()
    {
        Dictionary<string, SRgba<byte>> expected = CreateExpected();
        Assert.Equal(149, expected.Count);
        Assert.Equal(149, CssColors.All.Count);
        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), CssColors.All.Keys.Order(StringComparer.Ordinal));
        foreach ((string keyword, SRgba<byte> value) in expected)
        {
            Assert.Equal(keyword.ToLowerInvariant(), keyword);
            Assert.Equal(value, CssColors.All[keyword].ToCodes());
            Assert.True(CssColors.TryGet(keyword, out SRgba8 actual), keyword);
            Assert.Equal(value, actual.ToCodes());
            Assert.Equal(keyword == "transparent" ? (byte)0 : (byte)255, actual.A);
        }
    }

    /// <summary>The catalog exposes only All and TryGet, with no former global named fields.</summary>
    [Fact]
    public void PublicSurfaceIsOnlyTheAgreedCatalog()
    {
        Type type = typeof(CssColors);
        Assert.True(type.IsAbstract && type.IsSealed);
        const BindingFlags Flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        FieldInfo[] fields = type.GetFields(Flags);
        Assert.Empty(fields);

        PropertyInfo property = Assert.Single(type.GetProperties(Flags));
        Assert.Equal("All", property.Name);
        Assert.Equal(typeof(IReadOnlyDictionary<string, SRgba8>), property.PropertyType);
        Assert.Null(property.SetMethod);
        Assert.Equal(new[] { "TryGet", "get_All" }, type.GetMethods(Flags).Select(method => method.Name).Order(StringComparer.Ordinal));
        Assert.Empty(type.GetConstructors(Flags));
        Assert.Empty(type.GetEvents(Flags));
        Assert.Empty(type.GetNestedTypes(BindingFlags.Public));
    }

    /// <summary>Aliases retain separate names, and frequently confused CSS values stay distinct.</summary>
    [Fact]
    public void AliasesAndCharacteristicColorsHaveCssSemantics()
    {
        string[] grayNames = ["gray", "darkgray", "dimgray", "lightgray", "slategray", "darkslategray", "lightslategray"];
        foreach (string gray in grayNames)
        {
            Assert.Equal(CssColors.All[gray], CssColors.All[gray.Replace("gray", "grey", StringComparison.Ordinal)]);
        }

        Assert.Equal(SRgba8.Aqua, SRgba8.Cyan);
        Assert.Equal(SRgba8.Fuchsia, SRgba8.Magenta);
        Assert.Equal(new SRgba<byte>(0, 128, 0, 255), SRgba8.Green.ToCodes());
        Assert.Equal(new SRgba<byte>(0, 255, 0, 255), SRgba8.Lime.ToCodes());
        Assert.NotEqual(SRgba8.Green, SRgba8.Lime);
        Assert.Equal(new SRgba<byte>(102, 51, 153, 255), SRgba8.RebeccaPurple.ToCodes());
        Assert.Equal(new SRgba<byte>(100, 149, 237, 255), SRgba8.CornflowerBlue.ToCodes());
        Assert.Equal(new SRgba<byte>(0, 0, 0, 0), SRgba8.Transparent.ToCodes());
        Assert.NotEqual(SRgba8.White.WithAlpha(0), SRgba8.Transparent);
    }

    /// <summary>Lookup is ordinal case-insensitive, including in a Turkish culture.</summary>
    [Fact]
    public void LookupIgnoresOrdinalCaseRatherThanCurrentCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            foreach ((string name, SRgba<byte> value) in CreateExpected())
            {
                string upper = name.ToUpperInvariant();
                string mixed = string.Concat(name.Select((letter, index) => index % 2 == 0 ? char.ToUpperInvariant(letter) : letter));
                Assert.True(CssColors.TryGet(upper, out SRgba8 actual));
                Assert.Equal(value, actual.ToCodes());
                Assert.True(CssColors.TryGet(mixed, out actual));
                Assert.Equal(value, actual.ToCodes());
                Assert.Equal(value, CssColors.All[upper].ToCodes());
                Assert.Equal(value, CssColors.All[mixed].ToCodes());
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>Lookup does not become a CSS parser, whitespace normalizer, or theme resolver.</summary>
    [Fact]
    public void InvalidNamesReturnFalseAndDefault()
    {
        string?[] invalid = [null, string.Empty, " ", " red", "red ", "\tred\n", "red\0", "unknown", "#ff0000", "ff0000", "rgb(255, 0, 0)", "rgba(0,0,0,0)", "hsl(0 100% 50%)", "currentColor", "Canvas", "CanvasText", "ButtonFace", "AccentColor", "inherit", "initial", "revert", "none", "lİme"];
        foreach (string? name in invalid)
        {
            SRgba8 result = SRgba8.Red;
            Assert.False(CssColors.TryGet(name, out result));
            Assert.Equal(default, result);
            if (name is not null)
            {
                Assert.False(CssColors.All.ContainsKey(name));
            }
        }
    }

    /// <summary>Raw casts preserve 255 codes; explicit normalization supplies fractional values.</summary>
    [Fact]
    public void CodesRequireExplicitNormalizationForEveryNumericStorage()
    {
        Assert.Equal(new SRgba<float>(100, 149, 237, 255), SRgba8.CornflowerBlue.ToCodes().ConvertChecked<float>());
        Assert.Equal(new SRgba<float>(1, 0, 0, 1), SRgba8.Red.ToCodes().NormalizeUnorm<float>(255));
        CheckNormalization<byte>();
        CheckNormalization<short>();
        CheckNormalization<ushort>();
        CheckNormalization<int>();
        CheckNormalization<uint>();
        CheckNormalization<long>();
        CheckNormalization<ulong>();
        CheckNormalization<nint>();
        CheckNormalization<nuint>();
        CheckNormalization<Int128>();
        CheckNormalization<UInt128>();
        CheckNormalization<BigInteger>();
        CheckNormalization<decimal>();
        CheckNormalization<Half>();
        CheckNormalization<float>();
        CheckNormalization<double>();
        Assert.Throws<OverflowException>(() => SRgba8.CornflowerBlue.ToCodes().ConvertChecked<sbyte>());
    }

    /// <summary>The frozen map rejects all mutation paths and gives callers value copies.</summary>
    [Fact]
    public void AllIsFrozenAndCannotBeMutated()
    {
        IReadOnlyDictionary<string, SRgba8> all = CssColors.All;
        Assert.Same(all, CssColors.All);
        FrozenDictionary<string, SRgba8> frozen = Assert.IsAssignableFrom<FrozenDictionary<string, SRgba8>>(all);
        Assert.Equal(StringComparer.OrdinalIgnoreCase, frozen.Comparer);
        if (all is IDictionary<string, SRgba8> generic)
        {
            Assert.True(generic.IsReadOnly);
            Assert.Throws<NotSupportedException>(() => generic["red"] = default);
            Assert.Throws<NotSupportedException>(() => generic.Add("notacolor", default));
            Assert.Throws<NotSupportedException>(() => generic.Remove("red"));
            Assert.Throws<NotSupportedException>(() => generic.Clear());
        }

        if (all is IDictionary dictionary)
        {
            Assert.True(dictionary.IsReadOnly);
            Assert.Throws<NotSupportedException>(() => dictionary["red"] = default(SRgba8));
            Assert.Throws<NotSupportedException>(() => dictionary.Clear());
        }

        SRgba8 copy = all["red"].WithAlpha(0);
        Assert.Equal((byte)0, copy.A);
        Assert.Equal(new SRgba<byte>(255, 0, 0, 255), all["red"].ToCodes());
        Assert.Equal(149, all.Count);
        Assert.False(all.ContainsKey("notacolor"));
    }
}
