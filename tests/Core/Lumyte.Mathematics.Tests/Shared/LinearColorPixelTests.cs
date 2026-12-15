using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Independent byte oracles for every format, endian and failure boundary.</summary>
public sealed partial class LinearColorPixelTests
{
    private enum FormatCase
    {
        Rgb8Unorm,
        Bgr8Unorm,
        Rgba8Unorm,
        Bgra8Unorm,
        Argb8Unorm,
        Abgr8Unorm,
        Rgb16Unorm,
        Bgr16Unorm,
        Rgba16Unorm,
        Bgra16Unorm,
        Gray8Unorm,
        Gray16Unorm,
        GrayAlpha8Unorm,
        GrayAlpha16Unorm,
        Rgb565Unorm,
        Rgba4444Unorm,
        Rgba5551Unorm,
        Rgba1010102Unorm,
        Bgra1010102Unorm,
        Rgba8Snorm,
        Rgba16Snorm,
        Rgb16Float,
        Rgba16Float,
        Rgb32Float,
        Rgba32Float,
        Rgb64Float,
        Rgba64Float,
    }

    private static LRgba<double> Decode(ReadOnlySpan<byte> source, FormatCase format, ColorByteOrder order) => format switch
    {
        FormatCase.Rgb8Unorm => LRgb<double>.DecodePixel(source, ColorComponentEncoding.Unorm8, order).ToRgba(1),
        FormatCase.Bgr8Unorm => LBgr<double>.DecodePixel(source, ColorComponentEncoding.Unorm8, order).ToRgba(1),
        FormatCase.Rgba8Unorm => LRgba<double>.DecodePixel(source, ColorComponentEncoding.Unorm8, order),
        FormatCase.Bgra8Unorm => LBgra<double>.DecodePixel(source, ColorComponentEncoding.Unorm8, order).ToRgba(),
        FormatCase.Argb8Unorm => LArgb<double>.DecodePixel(source, ColorComponentEncoding.Unorm8, order).ToRgba(),
        FormatCase.Abgr8Unorm => LAbgr<double>.DecodePixel(source, ColorComponentEncoding.Unorm8, order).ToRgba(),
        FormatCase.Rgb16Unorm => LRgb<double>.DecodePixel(source, ColorComponentEncoding.Unorm16, order).ToRgba(1),
        FormatCase.Bgr16Unorm => LBgr<double>.DecodePixel(source, ColorComponentEncoding.Unorm16, order).ToRgba(1),
        FormatCase.Rgba16Unorm => LRgba<double>.DecodePixel(source, ColorComponentEncoding.Unorm16, order),
        FormatCase.Bgra16Unorm => LBgra<double>.DecodePixel(source, ColorComponentEncoding.Unorm16, order).ToRgba(),
        FormatCase.Gray8Unorm => LGray<double>.DecodePixel(source, ColorComponentEncoding.Unorm8, order).ToRgba(1),
        FormatCase.Gray16Unorm => LGray<double>.DecodePixel(source, ColorComponentEncoding.Unorm16, order).ToRgba(1),
        FormatCase.GrayAlpha8Unorm => LGrayAlpha<double>.DecodePixel(source, ColorComponentEncoding.Unorm8, order).ToRgba(),
        FormatCase.GrayAlpha16Unorm => LGrayAlpha<double>.DecodePixel(source, ColorComponentEncoding.Unorm16, order).ToRgba(),
        FormatCase.Rgb565Unorm => RawRgb565.Read(source, order).InterpretLinear<double>(),
        FormatCase.Rgba4444Unorm => RawRgba4444.Read(source, order).InterpretLinear<double>(),
        FormatCase.Rgba5551Unorm => RawRgba5551.Read(source, order).InterpretLinear<double>(),
        FormatCase.Rgba1010102Unorm => RawRgba1010102.Read(source, order).InterpretLinear<double>(),
        FormatCase.Bgra1010102Unorm => RawBgra1010102.Read(source, order).InterpretLinear<double>(),
        FormatCase.Rgba8Snorm => LRgba<double>.DecodePixel(source, ColorComponentEncoding.Snorm8, order),
        FormatCase.Rgba16Snorm => LRgba<double>.DecodePixel(source, ColorComponentEncoding.Snorm16, order),
        FormatCase.Rgb16Float => LRgb<double>.DecodePixel(source, ColorComponentEncoding.Float16, order).ToRgba(1),
        FormatCase.Rgba16Float => LRgba<double>.DecodePixel(source, ColorComponentEncoding.Float16, order),
        FormatCase.Rgb32Float => LRgb<double>.DecodePixel(source, ColorComponentEncoding.Float32, order).ToRgba(1),
        FormatCase.Rgba32Float => LRgba<double>.DecodePixel(source, ColorComponentEncoding.Float32, order),
        FormatCase.Rgb64Float => LRgb<double>.DecodePixel(source, ColorComponentEncoding.Float64, order).ToRgba(1),
        FormatCase.Rgba64Float => LRgba<double>.DecodePixel(source, ColorComponentEncoding.Float64, order),
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    private static int Write(LRgba<double> color, Span<byte> destination, FormatCase format, ColorByteOrder order) => format switch
    {
        FormatCase.Rgb8Unorm => LRgb<double>.FromRgba(color).WritePixel(destination, ColorComponentEncoding.Unorm8, order),
        FormatCase.Bgr8Unorm => LBgr<double>.FromRgba(color).WritePixel(destination, ColorComponentEncoding.Unorm8, order),
        FormatCase.Rgba8Unorm => color.WritePixel(destination, ColorComponentEncoding.Unorm8, order),
        FormatCase.Bgra8Unorm => LBgra<double>.FromRgba(color).WritePixel(destination, ColorComponentEncoding.Unorm8, order),
        FormatCase.Argb8Unorm => LArgb<double>.FromRgba(color).WritePixel(destination, ColorComponentEncoding.Unorm8, order),
        FormatCase.Abgr8Unorm => LAbgr<double>.FromRgba(color).WritePixel(destination, ColorComponentEncoding.Unorm8, order),
        FormatCase.Rgb16Unorm => LRgb<double>.FromRgba(color).WritePixel(destination, ColorComponentEncoding.Unorm16, order),
        FormatCase.Bgr16Unorm => LBgr<double>.FromRgba(color).WritePixel(destination, ColorComponentEncoding.Unorm16, order),
        FormatCase.Rgba16Unorm => color.WritePixel(destination, ColorComponentEncoding.Unorm16, order),
        FormatCase.Bgra16Unorm => LBgra<double>.FromRgba(color).WritePixel(destination, ColorComponentEncoding.Unorm16, order),
        FormatCase.Gray8Unorm => LGray<double>.FromRgba(color).WritePixel(destination, ColorComponentEncoding.Unorm8, order),
        FormatCase.Gray16Unorm => LGray<double>.FromRgba(color).WritePixel(destination, ColorComponentEncoding.Unorm16, order),
        FormatCase.GrayAlpha8Unorm => LGrayAlpha<double>.FromRgba(color).WritePixel(destination, ColorComponentEncoding.Unorm8, order),
        FormatCase.GrayAlpha16Unorm => LGrayAlpha<double>.FromRgba(color).WritePixel(destination, ColorComponentEncoding.Unorm16, order),
        FormatCase.Rgb565Unorm => RawRgb565.FromLinear(color).Write(destination, order),
        FormatCase.Rgba4444Unorm => RawRgba4444.FromLinear(color).Write(destination, order),
        FormatCase.Rgba5551Unorm => RawRgba5551.FromLinear(color).Write(destination, order),
        FormatCase.Rgba1010102Unorm => RawRgba1010102.FromLinear(color).Write(destination, order),
        FormatCase.Bgra1010102Unorm => RawBgra1010102.FromLinear(color).Write(destination, order),
        FormatCase.Rgba8Snorm => color.WritePixel(destination, ColorComponentEncoding.Snorm8, order),
        FormatCase.Rgba16Snorm => color.WritePixel(destination, ColorComponentEncoding.Snorm16, order),
        FormatCase.Rgb16Float => LRgb<double>.FromRgba(color).WritePixel(destination, ColorComponentEncoding.Float16, order),
        FormatCase.Rgba16Float => color.WritePixel(destination, ColorComponentEncoding.Float16, order),
        FormatCase.Rgb32Float => LRgb<double>.FromRgba(color).WritePixel(destination, ColorComponentEncoding.Float32, order),
        FormatCase.Rgba32Float => color.WritePixel(destination, ColorComponentEncoding.Float32, order),
        FormatCase.Rgb64Float => LRgb<double>.FromRgba(color).WritePixel(destination, ColorComponentEncoding.Float64, order),
        FormatCase.Rgba64Float => color.WritePixel(destination, ColorComponentEncoding.Float64, order),
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    private static void CheckBatch(FormatCase format, ColorByteOrder order, byte[] bytes, LRgba<double> expected)
    {
        switch (format)
        {
            case FormatCase.Rgb8Unorm:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Unorm8, LRgb<double>.FromRgba(expected));
                break;
            case FormatCase.Bgr8Unorm:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Unorm8, LBgr<double>.FromRgba(expected));
                break;
            case FormatCase.Rgba8Unorm:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Unorm8, expected);
                break;
            case FormatCase.Bgra8Unorm:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Unorm8, LBgra<double>.FromRgba(expected));
                break;
            case FormatCase.Argb8Unorm:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Unorm8, LArgb<double>.FromRgba(expected));
                break;
            case FormatCase.Abgr8Unorm:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Unorm8, LAbgr<double>.FromRgba(expected));
                break;
            case FormatCase.Rgb16Unorm:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Unorm16, LRgb<double>.FromRgba(expected));
                break;
            case FormatCase.Bgr16Unorm:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Unorm16, LBgr<double>.FromRgba(expected));
                break;
            case FormatCase.Rgba16Unorm:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Unorm16, expected);
                break;
            case FormatCase.Bgra16Unorm:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Unorm16, LBgra<double>.FromRgba(expected));
                break;
            case FormatCase.Gray8Unorm:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Unorm8, LGray<double>.FromRgba(expected));
                break;
            case FormatCase.Gray16Unorm:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Unorm16, LGray<double>.FromRgba(expected));
                break;
            case FormatCase.GrayAlpha8Unorm:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Unorm8, LGrayAlpha<double>.FromRgba(expected));
                break;
            case FormatCase.GrayAlpha16Unorm:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Unorm16, LGrayAlpha<double>.FromRgba(expected));
                break;
            case FormatCase.Rgb565Unorm:
                CheckPackedBatch(bytes, order, RawRgb565.FromLinear(expected));
                break;
            case FormatCase.Rgba4444Unorm:
                CheckPackedBatch(bytes, order, RawRgba4444.FromLinear(expected));
                break;
            case FormatCase.Rgba5551Unorm:
                CheckPackedBatch(bytes, order, RawRgba5551.FromLinear(expected));
                break;
            case FormatCase.Rgba1010102Unorm:
                CheckPackedBatch(bytes, order, RawRgba1010102.FromLinear(expected));
                break;
            case FormatCase.Bgra1010102Unorm:
                CheckPackedBatch(bytes, order, RawBgra1010102.FromLinear(expected));
                break;
            case FormatCase.Rgba8Snorm:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Snorm8, expected);
                break;
            case FormatCase.Rgba16Snorm:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Snorm16, expected);
                break;
            case FormatCase.Rgb16Float:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Float16, LRgb<double>.FromRgba(expected));
                break;
            case FormatCase.Rgba16Float:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Float16, expected);
                break;
            case FormatCase.Rgb32Float:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Float32, LRgb<double>.FromRgba(expected));
                break;
            case FormatCase.Rgba32Float:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Float32, expected);
                break;
            case FormatCase.Rgb64Float:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Float64, LRgb<double>.FromRgba(expected));
                break;
            case FormatCase.Rgba64Float:
                CheckTypedBatch(bytes, order, ColorComponentEncoding.Float64, expected);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format));
        }
    }

    private static void CheckTypedBatch<TPixel>(byte[] bytes, ColorByteOrder order, ColorComponentEncoding encoding, TPixel expected)
        where TPixel : IColorPixel<TPixel>
    {
        var decoded = new TPixel[3];
        Color.DecodePixels<TPixel>([.. bytes, .. bytes, .. bytes, 0xEF], decoded, encoding, order);
        Assert.All(decoded, value => Assert.Equal(expected, value));
        byte[] output = Enumerable.Repeat((byte)0xCD, (bytes.Length * 3) + 1).ToArray();
        Color.WritePixels<TPixel>(decoded, output, encoding, order);
        Assert.Equal(bytes.Concat(bytes).Concat(bytes), output[..^1]);
        Assert.Equal(0xCD, output[^1]);
    }

    private static void CheckPackedBatch<TPixel>(byte[] bytes, ColorByteOrder order, TPixel expected)
        where TPixel : IPackedColorPixel<TPixel>
    {
        var decoded = new TPixel[3];
        Color.ReadPackedPixels<TPixel>([.. bytes, .. bytes, .. bytes, 0xEF], decoded, order);
        Assert.All(decoded, value => Assert.Equal(expected, value));
        byte[] output = Enumerable.Repeat((byte)0xCD, (bytes.Length * 3) + 1).ToArray();
        Color.WritePackedPixels<TPixel>(decoded, output, order);
        Assert.Equal(bytes.Concat(bytes).Concat(bytes), output[..^1]);
        Assert.Equal(0xCD, output[^1]);
    }

    private static Span<LRgba<double>> OversizedPixels() => MemoryMarshal.CreateSpan(ref Unsafe.NullRef<LRgba<double>>(), (int.MaxValue / 32) + 1);

    private static (byte[] Bytes, LRgba<double> Color) Oracle(FormatCase format, ColorByteOrder order)
    {
        string name = format.ToString();
        if (format is FormatCase.Rgb565Unorm)
        {
            return (Words([(17UL << 11) | (42UL << 5) | 3], 2, order), new(17d / 31, 42d / 63, 3d / 31, 1));
        }

        if (format is FormatCase.Rgba4444Unorm)
        {
            return (Words([0x1A3E], 2, order), new(1d / 15, 10d / 15, 3d / 15, 14d / 15));
        }

        if (format is FormatCase.Rgba5551Unorm)
        {
            return (Words([(17UL << 11) | (10UL << 6) | (3UL << 1) | 1], 2, order), new(17d / 31, 10d / 31, 3d / 31, 1));
        }

        if (format is FormatCase.Rgba1010102Unorm or FormatCase.Bgra1010102Unorm)
        {
            bool bgra = format == FormatCase.Bgra1010102Unorm;
            return (Words([17UL | (666UL << 10) | (333UL << 20) | (2UL << 30)], 4, order), new((bgra ? 333d : 17d) / 1023, 666d / 1023, (bgra ? 17d : 333d) / 1023, 2d / 3));
        }

        int width = name.Contains("64", StringComparison.Ordinal) ? 8 : name.Contains("32", StringComparison.Ordinal) ? 4 : name.Contains("16", StringComparison.Ordinal) ? 2 : 1;
        string channels = name.StartsWith("GrayAlpha", StringComparison.Ordinal) ? "YA" : name.StartsWith("Gray", StringComparison.Ordinal) ? "Y" : name[..name.IndexOfAny(['8', '1', '3', '6'])].ToUpperInvariant();
        bool floating = name.Contains("Float", StringComparison.Ordinal);
        bool signed = name.Contains("Snorm", StringComparison.Ordinal);
        ulong[] words = channels.Select(channel => floating ? channel switch
        {
            'R' => width == 2 ? 0xC000UL : width == 4 ? 0xC0000000UL : 0xC000000000000000UL,
            'G' => width == 2 ? 0x3400UL : width == 4 ? 0x3E800000UL : 0x3FD0000000000000UL,
            'B' => width == 2 ? 0x4800UL : width == 4 ? 0x41000000UL : 0x4020000000000000UL,
            _ => width == 2 ? 0x3800UL : width == 4 ? 0x3F000000UL : 0x3FE0000000000000UL,
        } : signed ? channel switch { 'R' => width == 1 ? 193UL : 49153UL, 'G' => 17UL, 'B' => width == 1 ? 127UL : 32767UL, _ => 0UL }
        : channel switch { 'R' or 'Y' => width == 1 ? 17UL : 0x1234UL, 'G' => width == 1 ? 101UL : 0x5678UL, 'B' => width == 1 ? 231UL : 0x9ABCUL, _ => width == 1 ? 203UL : 0xDEF0UL }).ToArray();
        double max = width == 1 ? 255 : 65535;
        double r = floating ? -2 : signed ? (width == 1 ? -63d / 127 : -16383d / 32767) : (width == 1 ? 17d : 0x1234) / max;
        double g = floating ? 0.25 : signed ? 17d / (width == 1 ? 127 : 32767) : (width == 1 ? 101d : 0x5678) / max;
        double b = floating ? 8 : signed ? 1 : (width == 1 ? 231d : 0x9ABC) / max;
        double a = !channels.Contains('A') ? 1 : floating ? 0.5 : signed ? 0 : (width == 1 ? 203d : 0xDEF0) / max;
        if (channels.Contains('Y'))
        {
            g = b = r;
        }

        return (Words(words, width, order), new(r, g, b, a));
    }

    private static byte[] Words(ulong[] words, int width, ColorByteOrder order) => words.SelectMany(word => Enumerable.Range(0, width).Select(i => (byte)(word >> (8 * (order == ColorByteOrder.LittleEndian ? i : width - 1 - i))))).ToArray();
}
