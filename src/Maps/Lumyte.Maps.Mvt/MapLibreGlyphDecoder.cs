using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Lumyte.Maps.Mvt;

/// <summary>Strict bounded MapLibre glyph PBF range decoder using the existing protobuf-net wire adapter.</summary>
public static class MapLibreGlyphDecoder
{
    private static readonly UTF8Encoding _utf8 = new(false, true);

    /// <summary>Copies one explicitly selected font stack and Unicode range outside recording.</summary>
    /// <param name="input">Uncompressed PBF, bounded by the supplied input/reservation profile.</param>
    /// <param name="expectedFontStack">Exact font-stack identity, at most4096 UTF16 units.</param>
    /// <param name="rangeStart">256-aligned Unicode range start; surrogate-only ranges reject.</param>
    /// <param name="profile">Existing immutable CPU allocation/input/attribute/count/texel limits.</param>
    /// <param name="cancellationToken">Preparation stop signal checked before/after bounded wire scans and glyph work.</param>
    /// <returns>Input-independent bitmap/metrics snapshot; no network, SDF profile, font shaping or GPU upload.</returns>
    public static MapLibreGlyphRange Decode(ReadOnlyMemory<byte> input, string expectedFontStack, int rangeStart, MapTileLoadProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedFontStack);
        ArgumentNullException.ThrowIfNull(profile);
        if (expectedFontStack.Length > 4096 || rangeStart < 0 || rangeStart > 0x10ff00 || rangeStart % 256 != 0 || rangeStart is >= 0xd800 and <= 0xdf00)
        {
            throw new ArgumentOutOfRangeException(nameof(rangeStart));
        }

        if (input.Length > 4 * 1024 * 1024)
        {
            throw new InvalidDataException("Glyph input exceeds the four-MiB hard cap.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return DecodeCore(input, expectedFontStack, rangeStart, profile, cancellationToken);
        }
        catch (Exception exception) when (exception is ProtoBuf.ProtoException or EndOfStreamException or OverflowException or InvalidOperationException or DecoderFallbackException)
        {
            throw new InvalidDataException("Malformed glyph protobuf input.", exception);
        }
    }

    private static MapLibreGlyphRange DecodeCore(ReadOnlyMemory<byte> input, string expected, int start, MapTileLoadProfile profile, CancellationToken token)
    {
        var budget = new DecodeBudget(profile, input.Length);
        budget.Charge(512, false);
        var reader = new MvtWireReader(input, budget);
        MapLibreGlyphRange? result = null;
        try
        {
            while (!reader.End)
            {
                token.ThrowIfCancellationRequested();
                int tag = reader.Tag();
                if (tag == 10)
                {
                    Require(result is null, "Exactly one selected font stack is permitted.");
                    result = Stack(reader.Message(), input.Length, expected, start, budget, token);
                }
                else
                {
                    Require(tag >> 3 != 1, "Invalid font-stack wire type.");
                    reader.Skip(tag & 7);
                }
            }

            token.ThrowIfCancellationRequested();
            Require(result is not null, "Missing selected font stack.");
            return result!;
        }
        finally
        {
            reader.Dispose();
        }
    }

    private static MapLibreGlyphRange Stack(ReadOnlyMemory<byte> bytes, int inputLength, string expected, int start, DecodeBudget budget, CancellationToken token)
    {
        MapLibreGlyph[] scratch = budget.Array<MapLibreGlyph>(256, 8, false);
        int count = 0;
        string? name = null;
        string? range = null;
        var reader = new MvtWireReader(bytes, budget);
        try
        {
            while (!reader.End)
            {
                token.ThrowIfCancellationRequested();
                int tag = reader.Tag();
                if (tag is 10 or 18)
                {
                    Require(tag == 10 ? name is null : range is null, "Duplicate font-stack metadata.");
                    ReadOnlySpan<byte> value = reader.StringBytes(budget);
                    Require(value.Length <= (tag == 10 ? 16384 : 32), "Font-stack metadata capacity exceeded.");
                    budget.Attributes(value.Length);
                    budget.Charge(32 + (2L * value.Length));
                    string text = _utf8.GetString(value);
                    if (tag == 10)
                    {
                        name = text;
                        Require(name == expected, "Font-stack identity mismatch.");
                    }
                    else
                    {
                        range = text;
                        Require(range == string.Create(CultureInfo.InvariantCulture, $"{start}-{start + 255}"), "Glyph range identity mismatch.");
                    }
                }
                else if (tag == 26)
                {
                    Require(count < 256, "Glyph count exceeds one Unicode range.");
                    budget.Features(1);
                    MapLibreGlyph glyph = Glyph(reader.Message(), start, budget, token);
                    for (int index = 0; index < count; index++)
                    {
                        Require(scratch[index].Id != glyph.Id, "Duplicate glyph identity.");
                    }

                    scratch[count++] = glyph;
                }
                else
                {
                    Require(tag >> 3 is not (1 or 2 or 3), "Invalid glyph-stack wire type.");
                    reader.Skip(tag & 7);
                }
            }

            token.ThrowIfCancellationRequested();
            Require(name is not null && range is not null, "Missing font-stack identity or range.");
            MapLibreGlyph[] glyphs = budget.Array<MapLibreGlyph>(count, 8);
            scratch.AsSpan(0, count).CopyTo(glyphs);
            budget.Charge(128);
            return new(name!, start, ImmutableCollectionsMarshal.AsImmutableArray(glyphs), budget.Retained, budget.Total + inputLength);
        }
        finally
        {
            reader.Dispose();
        }
    }

    private static MapLibreGlyph Glyph(ReadOnlyMemory<byte> bytes, int start, DecodeBudget budget, CancellationToken token)
    {
        uint id = 0;
        int width = 0;
        int height = 0;
        int left = 0;
        int top = 0;
        int advance = 0;
        int seen = 0;
        byte[]? bitmap = null;
        var reader = new MvtWireReader(bytes, budget);
        try
        {
            while (!reader.End)
            {
                token.ThrowIfCancellationRequested();
                int tag = reader.Tag();
                int field = tag >> 3;
                if (field is >= 1 and <= 7)
                {
                    Require((seen & (1 << field)) == 0, "Duplicate glyph field.");
                    seen |= 1 << field;
                    Require((tag & 7) == (field == 2 ? 2 : 0), "Invalid glyph field wire type.");
                    switch (field)
                    {
                        case 1: id = reader.UInt32(); break;
                        case 2:
                            ReadOnlySpan<byte> raw = reader.StringBytes(budget);
                            Require(raw.Length <= 262 * 262, "Glyph bitmap capacity exceeded.");
                            budget.Vertices(raw.Length);
                            bitmap = budget.Array<byte>(raw.Length, 1);
                            raw.CopyTo(bitmap);
                            break;
                        case 3: width = checked((int)reader.UInt32()); break;
                        case 4: height = checked((int)reader.UInt32()); break;
                        case 5: left = checked((int)reader.SignedInt64()); break;
                        case 6: top = checked((int)reader.SignedInt64()); break;
                        case 7: advance = checked((int)reader.UInt32()); break;
                    }
                }
                else
                {
                    reader.Skip(tag & 7);
                }
            }

            Require(seen == 254 && id >= start && id <= start + 255 && id <= 0x10ffff && id is not (>= 0xd800 and <= 0xdfff), "Missing fields or out-of-range Unicode glyph.");
            Require(width is >= 0 and <= 256 && height is >= 0 and <= 256 && Math.Abs((long)left) <= 4096 && Math.Abs((long)top) <= 4096 && advance is >= 0 and <= 4096, "Glyph metrics exceed finite preparation bounds.");
            Require((width == 0 && height == 0 && bitmap!.Length == 0) || (width > 0 && height > 0 && bitmap!.Length == (width + 6) * (height + 6)), "Glyph bitmap must match ink plus three-texel border, or be a blank glyph.");
            token.ThrowIfCancellationRequested();
            budget.Charge(128);
            return new(id, width, height, left, top, advance, ImmutableCollectionsMarshal.AsImmutableArray(bitmap!));
        }
        finally
        {
            reader.Dispose();
        }
    }

    private static void Require(bool value, string message)
    {
        if (!value)
        {
            throw new InvalidDataException(message);
        }
    }
}
