# Mathematics

## 8ビットの色を0〜1に直す

「緑を切り替える」を押すと緑の成分が128と255の間で変わります。正規化後は約0.502と1です。

<!-- lumyte:example id=normalize kind=signals -->
```csharp
using Lumyte.Mathematics.Colors;

byte green = 128;
preview.Text("緑（8ビット）", () => green);
preview.Text("緑（正規化後）", () => new SRgba8(255, green, 0).ToNormalized<double>().G);
preview.Button("緑を切り替える", () => green = green == 128 ? (byte)255 : (byte)128);
```

<!-- lumyte:verify -->
```csharp
if (new SRgba8(255, green, 0).ToNormalized<double>().G != 128d / 255)
{
    throw new InvalidOperationException("Unexpected preview state.");
}
```

正規化は数の範囲を変える操作で、ガンマ変換ではありません。元の符号値を保ちたい場合は `ToCodes()` を使います。

[描画 Playground](../graphics/drawing2d/paint.md)で色と半径を比べます。距離の 2 乗を使って[コインとの当たり判定](../game/collection.md)も試せます。

## 手元での実行と検証

公開APIによる色変換・2D／3D幾何・数値型ごとの演算を確認します。整数・decimal・BigIntegerなどの境界条件も実行例内で検証します。

## 実行環境と操作

An ordinary console project references Mathematics without friend-assembly access. It exercises the public `Geometry2D` / `Geometry3D` entry points, generic integer/decimal/BigInteger geometry, float BCL versus double FMA arithmetic, streaming struct sinks, and SIMD span operations. It also exercises explicit `SGray<byte>`, `SGray<double>`, `SGrayAlpha<decimal>`, `SRgb<int>`, `SBgra<double>` layouts, `RawRgb565` packed bits, typed component/packed batches, `SHsla<T>` / `SHsva<T>`, the explicit encoded → linear → premultiply → unpremultiply → encoded pipeline. Raw packed words expose FromSrgb / FromLinear and InterpretSrgb / InterpretLinear without hidden transfer. Both Srgb and Linear families retain custom numeric storage. Raw alpha is supplied explicitly; UNORM normalization adds opaque normalized alpha only at that named boundary. A reference-containing decimal-backed custom `INumber<T>` proves ordinary consumer support without assuming blittable storage.

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/mathematics/README.md#public-api
```

Assertions fail the process if a public operation returns an unexpected result. Shape-specific operations remain available on their value types. Arithmetic and boundary policies are explicit in method names, including `ContainsPolygonClosed`, `ContainsHalfOpenEdges`, `TransformAffineFused`, `TransformAffineChecked`, and BCL single-precision helpers.

The sample checks C# 14 static extension properties in `Lumyte.Mathematics.Colors`: `SRgba<float>.Red` is already normalized encoded sRGB, `LRgba<float>.Red` is linear, and `SRgba8.Red` / `SRgb<byte>.Red` are byte codes. Getters copy offline-precomputed readonly values; lookup performs no gamma, normalization or quantization. CLR initialization and struct copies are runtime operations, not literal constants. `CssColors.All/TryGet` retain the immutable 149-entry reference catalog; global named fields are removed. CSS parsing and contextual theme values remain out of scope.

Known receiver scalars use byte 255, ushort 65535, supported RGBA sbyte/short 127/32767, or normalized Half/float/double/decimal 1. Alpha-free receivers have no Transparent; Gray receivers expose only achromatic names; packed words spell the space explicitly, for example `RawRgb565.SRed/LRed`. Arbitrary generic/custom numeric types use `SRgba8.CornflowerBlue.ToCodes().ConvertChecked<T>()` rather than an unsupported generic palette property. This preserves raw code magnitudes; normalize explicitly if needed.

Drawing consumers use `canvas.FillRect(rect, SRgba<float>.Red)` or `PaintGraph2D.Solid(SRgba<float>.CornflowerBlue)`. UI properties and actual generated factories accept `widget.Fill = SRgba<float>.Red` and `Compose.Rectangle(SRgba<float>.Red)` directly: the value already has the target type, so the factory needs exactly one UiArgument conversion. Signals and animation use `Signal.Create<SRgba<float>>(SRgba<float>.Red)` and `Tween<SRgba<float>>`; nullable keys use `AnimationKey<SRgba<float>?>`. No manual normalization or explicit UiArgument constant wrapper is needed.

Custom `new SRgba8(255, 128, 0)` still implicitly normalizes into `SRgba<float>` without gamma or premultiplication. `default(SRgba8)` is transparent black. Explicit reverse casts validate unit components and quantize nearest-even, never clamp HDR. Common storage still accepts finite raw/HDR values; drawing and UI validate unit colors when accepting them.

## 実行コード

<!-- lumyte:example id=public-api -->
```csharp
global::Lumyte.Mathematics.Sample.Program.Run();
```

## 実行するコード

<!-- lumyte:declarations -->
```csharp
using System.Numerics;
using Lumyte.Mathematics.Colors;
using Lumyte.Mathematics.Geometry;

namespace Lumyte.Mathematics.Sample;

internal static class Program
{
    internal static void Run()
    {
        Require(new SRgba8(255, 0, 0) == SRgba8.Red, "Named colors are byte codes, not unit components");
        Require(SRgba8.CornflowerBlue.ToNormalized<double>().R == 100d / 255, "Palette explicit normalization");
        SRgba<float> paletteCodes = SRgba8.Red.ToCodes().ConvertChecked<float>();
        SRgba<float> paletteUnit = SRgba<float>.Red;
        Require(paletteCodes.R == 255f && paletteCodes.A == 255f, "Numeric cast preserves raw codes");
        Require(paletteUnit == new SRgba<float>(1, 0, 0, 1), "Float palette is already unit straight sRGB");
        Require(new SRgba<float>(-2, 4, 0, 3).WithAlpha(2).A == 2, "Common storage retains finite raw/HDR and nonunit alpha");
        Require(SRgba8.Transparent == default, "CSS transparent is black with zero alpha");
        Require(CssColors.TryGet("rebeccapurple", out SRgba8 rebecca) && rebecca.ToCodes().ToArgb32Codes() == 0xFF663399, "Named palette lookup");
        Require(CssColors.All.Count == 149 && !CssColors.TryGet("currentColor", out _), "Fixed keywords only, no contextual theme values");
        Require(SBgra<byte>.FromRgba(SRgba8.Red.ToCodes()).ToRgba() == SRgba8.Red.ToCodes(), "Palette raw layout conversion");
        Require(SGray<float>.Gray.Value == 128 / 255f, "Palette normalized grayscale layout");
        Require(SRgb<byte>.Red.R == 255 && SRgb<ushort>.Red.R == 65535, "UNORM palette code ranges");
        Require(SRgba<sbyte>.Red.R == 127 && SRgba<short>.Red.A == 32767, "SNORM palette code ranges");
        Require(SRgba<Half>.Red.R == (Half)1 && SRgba<double>.Red.A == 1 && SRgba<decimal>.Red.R == 1m, "Normalized palette scalar ranges");
        Require(LRgba<float>.Red == new LRgba<float>(1, 0, 0, 1), "Linear receiver palette");
        Require(RawRgb565.SRed.InterpretSrgb<float>() == SRgba<float>.Red, "Explicit packed sRGB palette");
        Require(RawRgb565.LRed.InterpretLinear<float>() == LRgba<float>.Red, "Explicit packed linear palette");
        Require(SRgba8.CornflowerBlue.ToCodes().ConvertChecked<ManagedDecimal>().NormalizeUnorm<decimal>(new(255)).R == 100m / 255, "Palette custom numeric conversion");
        var colorCodes = SRgba<byte>.FromArgb32Codes(0x80FF0000u);
        SRgba<double> normalizedColor = colorCodes.NormalizeUnorm<double>(byte.MaxValue);
        Require(normalizedColor.R == 1 && normalizedColor.A == 128d / 255, "Explicit code normalization");
        LRgba<double> linearColor = normalizedColor.ToLinear<double>().PremultiplyLinear<double>();
        Require(linearColor.R == normalizedColor.A, "Transfer and association");
        SRgba<double> encodedAgain = linearColor.UnpremultiplyLinear<double>().ToSrgb<double>();
        double expectedEncodedOne = (1.055 * Math.Pow(1, 1d / 2.4)) - 0.055;
        Require(encodedAgain.R == expectedEncodedOne && encodedAgain.A == normalizedColor.A, "Explicit unassociation and retained approximate encoding");
        var linearManaged = new LGray<ManagedDecimal>(new(128));
        Require(linearManaged.NormalizeUnorm<decimal>(new(255)).R == 128m / 255, "Custom linear numeric storage");
        var cyan = SRgba<double>.FromHsvSrgbDegrees(180m, 1m, 1m, 1m);
        Require(cyan == new SRgba<double>(0, 1, 1, 1), "Exact HSV color factory");
        byte[] pixel = new byte[4];
        SBgra<double>.FromRgba(cyan).WritePixel(pixel, ColorComponentEncoding.Unorm8, ColorByteOrder.LittleEndian);
        var decodedPixels = new SBgra<double>[1];
        Lumyte.Mathematics.Colors.Color.DecodePixels<SBgra<double>>(pixel, decodedPixels, ColorComponentEncoding.Unorm8, ColorByteOrder.LittleEndian);
        Require(decodedPixels[0].ToRgba() == cyan, "Typed batch pixel API");
        var grayCodes = new SGray<byte>(128);
        Require(grayCodes.ToRgba((byte)255) == new SRgba<byte>(128, 128, 128, 255), "Explicit opaque raw alpha");
        Require(grayCodes.NormalizeUnorm<double>(255) == new SRgba<double>(128d / 255, 128d / 255, 128d / 255, 1), "Gray byte normalization");
        Require(new SGray<double>(0.5).ToRgba(1) == new SRgba<double>(0.5, 0.5, 0.5, 1), "Gray double explicit alpha");
        Require(new SGrayAlpha<decimal>(0.25m, 0.5m).ToRgba() == new SRgba<decimal>(0.25m, 0.25m, 0.25m, 0.5m), "Gray alpha components");
        Require(new SRgb<int>(1, 2, 3).ToRgba(255).A == 255, "RGB does not guess opaque code");
        var packed = RawRgb565.FromSrgb(cyan);
        Require(RawRgb565.FromLinear(cyan.ToLinear<double>()).InterpretLinear<double>().G == 1, "Explicit linear packed interpretation");
        Require(packed.InterpretSrgb<double>() == cyan, "Concrete RGB565 value");
        byte[] packedBytes = new byte[2];
        Lumyte.Mathematics.Colors.Color.WritePackedPixels<RawRgb565>(new[] { packed }, packedBytes, ColorByteOrder.BigEndian);
        var packedCopy = new RawRgb565[1];
        Lumyte.Mathematics.Colors.Color.ReadPackedPixels<RawRgb565>(packedBytes, packedCopy, ColorByteOrder.BigEndian);
        Require(packedCopy[0] == packed, "Typed packed batch");
        Require(new SHsla<decimal>(180, 1, 0.5m, 1).ToRgba<double>() == cyan, "HSLA value");
        Require(new SHsva<decimal>(180, 1, 1, 1).ToRgba<double>() == cyan, "HSVA value");
        var managedGray = new SGray<ManagedDecimal>(new(128));
        Require(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<SGray<ManagedDecimal>>(), "Reference-containing custom layout");
        Require(managedGray.NormalizeUnorm<decimal>(new(255)).R == 128m / 255, "Custom INumber exact normalization");
        var colorMaximum = BigInteger.Pow(10, 400);
        Require(new SRgba<BigInteger>(0, colorMaximum, 0, colorMaximum).NormalizeUnorm<float>(colorMaximum).G == 1, "Huge exact UNORM maximum");

        // This ordinary project reference deliberately has no friend-assembly access or test dependencies.
        CheckPolygon<int>(100);
        CheckPolygon<decimal>(100m);
        CheckPolygon<BigInteger>(BigInteger.Pow(10, 400));

        Point2D<decimal> translated = Geometry2D.TransformAffineChecked(new Point2D<decimal>(1.25m, 2.5m), 1m, 0m, 0m, 1m, 3m, 4m);
        Require(translated == new Point2D<decimal>(4.25m, 6.5m), "Native decimal affine coefficients");
        Point2D<double> quadratic = Geometry2D.EvaluateQuadraticBezier<int, double>(new(0, 0), new(0, 2), new(2, 0), 0.5);
        Require(quadratic == new Point2D<double>(0.5, 1), "Explicit fractional curve result");

        CountingSink sink = default;
        Geometry2D.AppendFlattenedQuadraticBcl(Vector2.Zero, new Vector2(1, 2), new Vector2(2, 0), 0.01f, ref sink, 12);
        Geometry2D.AppendFlattenedCubicBcl(Vector2.Zero, new Vector2(0, 2), new Vector2(2, 2), new Vector2(2, 0), 0.01f, ref sink, 12);
        Require(sink.Count > 4 && sink.Last == new Vector2(2, 0), "Public constrained streaming struct sink");

        float[] x = Enumerable.Range(0, 257).Select(value => (float)value).ToArray();
        float[] y = Enumerable.Repeat(2f, x.Length).ToArray();
        float[] squared = new float[x.Length];
        Geometry2D.SquaredDistancesBcl(x, y, 1, 2, squared);
        for (int i = 0; i < squared.Length; i++)
        {
            Require(squared[i] == (i - 1) * (i - 1), "Float span batch including SIMD tail");
        }

        double[] xd = Array.ConvertAll(x, value => (double)value);
        double[] yd = Array.ConvertAll(y, value => (double)value);
        double[] squaredDouble = new double[x.Length];
        Geometry2D.SquaredDistancesBcl(xd, yd, 1, 2, squaredDouble);
        Require(squaredDouble[256] == 65025, "Double span batch");

        // BCL intentionally rounds the input to float; the generic double path does not.
        var precise = new Point2D<double>(16777217, 0);
        Point2D<double> fused = Geometry2D.TransformAffineFused(precise, Matrix3x2.Identity);
        var bcl = Vector2.Transform(new Vector2((float)precise.X, 0), Matrix3x2.Identity);
        Require(fused.X == 16777217 && bcl.X == 16777216, "Double FMA versus float BCL precision");
        Require(Geometry2D.DistanceToSegmentBcl(new Vector2(1, 1), Vector2.Zero, new Vector2(2, 0)) == 1, "BCL segment metric");
        Geometry2D.GetBoundsBcl(Vector2.Zero, Vector2.UnitX, Vector2.UnitY, Vector2.One, out Vector2 minimum, out Vector2 maximum);
        Require(minimum == Vector2.Zero && maximum == Vector2.One, "BCL bounds reduction");

        var origin = new Point3D<int>(0, 0, 0);
        var endpoint = new Point3D<int>(2, 3, 6);
        Require(Geometry3D.Distance<int, double>(origin, endpoint) == 7, "3D explicit-result distance");
        Require(Geometry3D.DistanceSquared<int, decimal>(origin, endpoint) == 49m, "3D decimal squared distance");
        Point3D<double> closest = Geometry3D.ClosestPointOnSegment<int, double>(new Segment3D<int>(origin, new Point3D<int>(2, 0, 0)), new Point3D<int>(1, 2, 0));
        Require(closest == new Point3D<double>(1, 0, 0), "3D explicit-result projection");
        AxisAlignedBox3D<int> bounds = Geometry3D.GetBounds<int>(new[] { origin, endpoint });
        Require(bounds.Contains(new Point3D<int>(1, 2, 3)), "3D closed bounds reduction");
        Console.WriteLine("Public mathematics consumer: all assertions passed (typed color layouts, packed words, HSL/HSV, custom numbers; geometry, spans, BCL/FMA, 3D).");
    }

    private static void CheckPolygon<T>(T size)
        where T : INumber<T>
    {
        Point2D<T>[] square = [new(T.Zero, T.Zero), new(size, T.Zero), new(size, size), new(T.Zero, size)];
        Require(Geometry2D.ContainsPolygonClosed<T>(square, new(T.One, T.One)), "Exact numeric polygon interior");
        Require(Geometry2D.ContainsPolygonClosed<T>(square, new(size, T.One)), "Closed polygon boundary");
        Require(!Geometry2D.ContainsPolygonClosed<T>(square, new(-T.One, T.One)), "Exact numeric polygon exterior");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private struct CountingSink : Geometry2D.IStreamingPointSink
    {
        public int Count;

        public Vector2 Last;

        public void Append(Vector2 point)
        {
            Count++;
            Last = point;
        }
    }
}
```

<!-- lumyte:declarations -->
```csharp
using System.Globalization;
using System.Numerics;

namespace Lumyte.Mathematics.Sample;

/// <summary>A decimal-backed number with a reference field, deliberately not unmanaged.</summary>
internal readonly struct ManagedDecimal(decimal value) : INumber<ManagedDecimal>
{
    private readonly decimal _value = value;
    private readonly string? _representation = value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Gets the additive identity.</summary>
    public static ManagedDecimal AdditiveIdentity => Zero;

    /// <summary>Gets the multiplicative identity.</summary>
    public static ManagedDecimal MultiplicativeIdentity => One;

    /// <summary>Gets zero.</summary>
    public static ManagedDecimal Zero => new(0);

    /// <summary>Gets one.</summary>
    public static ManagedDecimal One => new(1);

    /// <summary>Gets the decimal radix.</summary>
    public static int Radix => 10;

    /// <summary>Adds two values.</summary>
    public static ManagedDecimal operator +(ManagedDecimal left, ManagedDecimal right) => new(left._value + right._value);

    /// <summary>Adds two values with overflow checking.</summary>
    public static ManagedDecimal operator checked +(ManagedDecimal left, ManagedDecimal right) => new(checked(left._value + right._value));

    /// <summary>Subtracts two values.</summary>
    public static ManagedDecimal operator -(ManagedDecimal left, ManagedDecimal right) => new(left._value - right._value);

    /// <summary>Subtracts two values with overflow checking.</summary>
    public static ManagedDecimal operator checked -(ManagedDecimal left, ManagedDecimal right) => new(checked(left._value - right._value));

    /// <summary>Multiplies two values.</summary>
    public static ManagedDecimal operator *(ManagedDecimal left, ManagedDecimal right) => new(left._value * right._value);

    /// <summary>Multiplies two values with overflow checking.</summary>
    public static ManagedDecimal operator checked *(ManagedDecimal left, ManagedDecimal right) => new(checked(left._value * right._value));

    /// <summary>Divides two values.</summary>
    public static ManagedDecimal operator /(ManagedDecimal left, ManagedDecimal right) => new(left._value / right._value);

    /// <summary>Divides two values with overflow checking.</summary>
    public static ManagedDecimal operator checked /(ManagedDecimal left, ManagedDecimal right) => new(checked(left._value / right._value));

    /// <summary>Computes the remainder of two values.</summary>
    public static ManagedDecimal operator %(ManagedDecimal left, ManagedDecimal right) => new(left._value % right._value);

    /// <summary>Compares two values.</summary>
    public static bool operator ==(ManagedDecimal left, ManagedDecimal right) => left._value == right._value;

    /// <summary>Compares two values.</summary>
    public static bool operator !=(ManagedDecimal left, ManagedDecimal right) => left._value != right._value;

    /// <summary>Compares two values.</summary>
    public static bool operator <(ManagedDecimal left, ManagedDecimal right) => left._value < right._value;

    /// <summary>Compares two values.</summary>
    public static bool operator <=(ManagedDecimal left, ManagedDecimal right) => left._value <= right._value;

    /// <summary>Compares two values.</summary>
    public static bool operator >(ManagedDecimal left, ManagedDecimal right) => left._value > right._value;

    /// <summary>Compares two values.</summary>
    public static bool operator >=(ManagedDecimal left, ManagedDecimal right) => left._value >= right._value;

    /// <summary>Applies the unary numeric operator.</summary>
    public static ManagedDecimal operator +(ManagedDecimal value) => new(+value._value);

    /// <summary>Applies the unary numeric operator.</summary>
    public static ManagedDecimal operator -(ManagedDecimal value) => new(-value._value);

    /// <summary>Applies the checked unary numeric operator.</summary>
    public static ManagedDecimal operator checked -(ManagedDecimal value) => new(checked(-value._value));

    /// <summary>Applies the unary numeric operator.</summary>
    public static ManagedDecimal operator ++(ManagedDecimal value) => new(value._value + 1);

    /// <summary>Applies the checked unary numeric operator.</summary>
    public static ManagedDecimal operator checked ++(ManagedDecimal value) => new(checked(value._value + 1));

    /// <summary>Applies the unary numeric operator.</summary>
    public static ManagedDecimal operator --(ManagedDecimal value) => new(value._value - 1);

    /// <summary>Applies the checked unary numeric operator.</summary>
    public static ManagedDecimal operator checked --(ManagedDecimal value) => new(checked(value._value - 1));

    /// <summary>Delegates decimal magnitude arithmetic.</summary>
    public static ManagedDecimal Abs(ManagedDecimal x) => new(DecimalAbs(x._value));

    /// <summary>Delegates decimal magnitude arithmetic.</summary>
    public static ManagedDecimal MaxMagnitude(ManagedDecimal x, ManagedDecimal y) => new(DecimalMaxMagnitude(x._value, y._value));

    /// <summary>Delegates decimal magnitude arithmetic.</summary>
    public static ManagedDecimal MaxMagnitudeNumber(ManagedDecimal x, ManagedDecimal y) => new(DecimalMaxMagnitudeNumber(x._value, y._value));

    /// <summary>Delegates decimal magnitude arithmetic.</summary>
    public static ManagedDecimal MinMagnitude(ManagedDecimal x, ManagedDecimal y) => new(DecimalMinMagnitude(x._value, y._value));

    /// <summary>Delegates decimal magnitude arithmetic.</summary>
    public static ManagedDecimal MinMagnitudeNumber(ManagedDecimal x, ManagedDecimal y) => new(DecimalMinMagnitudeNumber(x._value, y._value));

    /// <summary>Delegates decimal classification.</summary>
    public static bool IsCanonical(ManagedDecimal value) => Classify<decimal>(value._value, "IsCanonical");

    /// <summary>Delegates decimal classification.</summary>
    public static bool IsComplexNumber(ManagedDecimal value) => Classify<decimal>(value._value, "IsComplexNumber");

    /// <summary>Delegates decimal classification.</summary>
    public static bool IsEvenInteger(ManagedDecimal value) => Classify<decimal>(value._value, "IsEvenInteger");

    /// <summary>Delegates decimal classification.</summary>
    public static bool IsFinite(ManagedDecimal value) => Classify<decimal>(value._value, "IsFinite");

    /// <summary>Delegates decimal classification.</summary>
    public static bool IsImaginaryNumber(ManagedDecimal value) => Classify<decimal>(value._value, "IsImaginaryNumber");

    /// <summary>Delegates decimal classification.</summary>
    public static bool IsInfinity(ManagedDecimal value) => Classify<decimal>(value._value, "IsInfinity");

    /// <summary>Delegates decimal classification.</summary>
    public static bool IsInteger(ManagedDecimal value) => Classify<decimal>(value._value, "IsInteger");

    /// <summary>Delegates decimal classification.</summary>
    public static bool IsNaN(ManagedDecimal value) => Classify<decimal>(value._value, "IsNaN");

    /// <summary>Delegates decimal classification.</summary>
    public static bool IsNegative(ManagedDecimal value) => Classify<decimal>(value._value, "IsNegative");

    /// <summary>Delegates decimal classification.</summary>
    public static bool IsNegativeInfinity(ManagedDecimal value) => Classify<decimal>(value._value, "IsNegativeInfinity");

    /// <summary>Delegates decimal classification.</summary>
    public static bool IsNormal(ManagedDecimal value) => Classify<decimal>(value._value, "IsNormal");

    /// <summary>Delegates decimal classification.</summary>
    public static bool IsOddInteger(ManagedDecimal value) => Classify<decimal>(value._value, "IsOddInteger");

    /// <summary>Delegates decimal classification.</summary>
    public static bool IsPositive(ManagedDecimal value) => Classify<decimal>(value._value, "IsPositive");

    /// <summary>Delegates decimal classification.</summary>
    public static bool IsPositiveInfinity(ManagedDecimal value) => Classify<decimal>(value._value, "IsPositiveInfinity");

    /// <summary>Delegates decimal classification.</summary>
    public static bool IsRealNumber(ManagedDecimal value) => Classify<decimal>(value._value, "IsRealNumber");

    /// <summary>Delegates decimal classification.</summary>
    public static bool IsSubnormal(ManagedDecimal value) => Classify<decimal>(value._value, "IsSubnormal");

    /// <summary>Delegates decimal classification.</summary>
    public static bool IsZero(ManagedDecimal value) => Classify<decimal>(value._value, "IsZero");

    /// <summary>Parses a decimal representation.</summary>
    public static ManagedDecimal Parse(string s, IFormatProvider? provider) => new(decimal.Parse(s, provider));

    /// <summary>Attempts to parse a decimal representation.</summary>
    public static bool TryParse(string? s, IFormatProvider? provider, out ManagedDecimal result)
    {
        bool success = decimal.TryParse(s, provider, out decimal parsed);
        result = new(parsed);
        return success;
    }

    /// <summary>Parses a decimal representation.</summary>
    public static ManagedDecimal Parse(string s, NumberStyles style, IFormatProvider? provider) => new(decimal.Parse(s, style, provider));

    /// <summary>Attempts to parse a decimal representation.</summary>
    public static bool TryParse(string? s, NumberStyles style, IFormatProvider? provider, out ManagedDecimal result)
    {
        bool success = decimal.TryParse(s, style, provider, out decimal parsed);
        result = new(parsed);
        return success;
    }

    /// <summary>Parses a decimal representation.</summary>
    public static ManagedDecimal Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => new(decimal.Parse(s, provider));

    /// <summary>Attempts to parse a decimal representation.</summary>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out ManagedDecimal result)
    {
        bool success = decimal.TryParse(s, provider, out decimal parsed);
        result = new(parsed);
        return success;
    }

    /// <summary>Parses a decimal representation.</summary>
    public static ManagedDecimal Parse(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider) => new(decimal.Parse(s, style, provider));

    /// <summary>Attempts to parse a decimal representation.</summary>
    public static bool TryParse(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider, out ManagedDecimal result)
    {
        bool success = decimal.TryParse(s, style, provider, out decimal parsed);
        result = new(parsed);
        return success;
    }

    /// <summary>Creates a value using decimal conversion semantics.</summary>
    public static ManagedDecimal CreateChecked<TOther>(TOther value)
        where TOther : INumberBase<TOther> => value is ManagedDecimal same ? same : new(decimal.CreateChecked(value));

    /// <summary>Converts from another numeric type.</summary>
    static bool INumberBase<ManagedDecimal>.TryConvertFromChecked<TOther>(TOther value, out ManagedDecimal result)
    {
        result = CreateChecked(value);
        return true;
    }

    /// <summary>Converts to another numeric type through decimal.</summary>
    static bool INumberBase<ManagedDecimal>.TryConvertToChecked<TOther>(ManagedDecimal value, out TOther result)
    {
        result = TOther.CreateChecked(value._value);
        return true;
    }

    /// <summary>Creates a value using decimal conversion semantics.</summary>
    public static ManagedDecimal CreateSaturating<TOther>(TOther value)
        where TOther : INumberBase<TOther> => value is ManagedDecimal same ? same : new(decimal.CreateSaturating(value));

    /// <summary>Converts from another numeric type.</summary>
    static bool INumberBase<ManagedDecimal>.TryConvertFromSaturating<TOther>(TOther value, out ManagedDecimal result)
    {
        result = CreateSaturating(value);
        return true;
    }

    /// <summary>Converts to another numeric type through decimal.</summary>
    static bool INumberBase<ManagedDecimal>.TryConvertToSaturating<TOther>(ManagedDecimal value, out TOther result)
    {
        result = TOther.CreateSaturating(value._value);
        return true;
    }

    /// <summary>Creates a value using decimal conversion semantics.</summary>
    public static ManagedDecimal CreateTruncating<TOther>(TOther value)
        where TOther : INumberBase<TOther> => value is ManagedDecimal same ? same : new(decimal.CreateTruncating(value));

    /// <summary>Converts from another numeric type.</summary>
    static bool INumberBase<ManagedDecimal>.TryConvertFromTruncating<TOther>(TOther value, out ManagedDecimal result)
    {
        result = CreateTruncating(value);
        return true;
    }

    /// <summary>Converts to another numeric type through decimal.</summary>
    static bool INumberBase<ManagedDecimal>.TryConvertToTruncating<TOther>(ManagedDecimal value, out TOther result)
    {
        result = TOther.CreateTruncating(value._value);
        return true;
    }

    /// <summary>Compares numeric values.</summary>
    public int CompareTo(ManagedDecimal other) => _value.CompareTo(other._value);

    /// <summary>Compares a boxed numeric value.</summary>
    public int CompareTo(object? obj) => obj is null ? 1 : obj is ManagedDecimal other ? CompareTo(other) : throw new ArgumentException("Expected a managed decimal.", nameof(obj));

    /// <summary>Tests numeric equality independently of representation.</summary>
    public bool Equals(ManagedDecimal other) => _value == other._value;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is ManagedDecimal other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => _value.GetHashCode();

    /// <inheritdoc/>
    public override string ToString() => _representation ?? "0";

    /// <summary>Formats the underlying decimal.</summary>
    public string ToString(string? format, IFormatProvider? formatProvider) => _value.ToString(format, formatProvider);

    /// <summary>Formats into a character span.</summary>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider) => _value.TryFormat(destination, out charsWritten, format, provider);

    private static decimal DecimalAbs(decimal x) => decimal.Abs(x);

    private static decimal DecimalMaxMagnitude(decimal x, decimal y) => Magnitude<decimal>(x, y, "MaxMagnitude");

    private static decimal DecimalMaxMagnitudeNumber(decimal x, decimal y) => Magnitude<decimal>(x, y, "MaxMagnitudeNumber");

    private static decimal DecimalMinMagnitude(decimal x, decimal y) => Magnitude<decimal>(x, y, "MinMagnitude");

    private static decimal DecimalMinMagnitudeNumber(decimal x, decimal y) => Magnitude<decimal>(x, y, "MinMagnitudeNumber");

    private static T Magnitude<T>(T x, T y, string operation)
        where T : INumberBase<T> => operation switch
        {
            "MaxMagnitude" => T.MaxMagnitude(x, y),
            "MaxMagnitudeNumber" => T.MaxMagnitudeNumber(x, y),
            "MinMagnitude" => T.MinMagnitude(x, y),
            _ => T.MinMagnitudeNumber(x, y),
        };

    private static bool Classify<T>(T value, string operation)
        where T : INumberBase<T> => operation switch
        {
            "IsCanonical" => T.IsCanonical(value),
            "IsComplexNumber" => T.IsComplexNumber(value),
            "IsEvenInteger" => T.IsEvenInteger(value),
            "IsFinite" => T.IsFinite(value),
            "IsImaginaryNumber" => T.IsImaginaryNumber(value),
            "IsInfinity" => T.IsInfinity(value),
            "IsInteger" => T.IsInteger(value),
            "IsNaN" => T.IsNaN(value),
            "IsNegative" => T.IsNegative(value),
            "IsNegativeInfinity" => T.IsNegativeInfinity(value),
            "IsNormal" => T.IsNormal(value),
            "IsOddInteger" => T.IsOddInteger(value),
            "IsPositive" => T.IsPositive(value),
            "IsPositiveInfinity" => T.IsPositiveInfinity(value),
            "IsRealNumber" => T.IsRealNumber(value),
            "IsSubnormal" => T.IsSubnormal(value),
            "IsZero" => T.IsZero(value),
            _ => throw new ArgumentException("Unknown classification.", nameof(operation)),
        };
}
```
