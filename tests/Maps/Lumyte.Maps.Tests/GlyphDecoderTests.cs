using System.Text;
using Lumyte.Maps.Mvt;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Hand-authored protobuf fixtures for bounded CPU glyph bitmap/metrics preparation.</summary>
public sealed class GlyphDecoderTests
{
    /// <summary>Raw alpha, signed bearings, spaces and supplementary Unicode preserve exact source identity and copies.</summary>
    /// <param name="start">Unicode block.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(0x1f600)]
    [InlineData(0x10ff00)]
    public void CopiesMetricsAndBitmaps(int start)
    {
        byte[] bitmap = Enumerable.Range(0, 56).Select(index => (byte)(index * 4)).ToArray();
        byte[] input = Document(start, [Glyph((uint)(start + 1), bitmap), Glyph((uint)(start + 2), [], 0, 0)], "Noto Sans,日本語");
        MapLibreGlyphRange decoded = MapLibreGlyphDecoder.Decode(input, "Noto Sans,日本語", start, new("glyphs"));
        Array.Fill(input, (byte)255);
        Assert.Equal(start, decoded.Start);
        Assert.Equal(start + 255, decoded.End);
        Assert.Equal("Noto Sans,日本語", decoded.FontStack);
        Assert.Equal(2, decoded.Glyphs.Length);
        MapLibreGlyph glyph = decoded.Glyphs[0];
        Assert.Equal(bitmap, glyph.Bitmap.ToArray());
        Assert.Equal(1, glyph.Width);
        Assert.Equal(2, glyph.Height);
        Assert.Equal(-3, glyph.Left);
        Assert.Equal(7, glyph.Top);
        Assert.Equal(9, glyph.Advance);
        Assert.Empty(decoded.Glyphs[1].Bitmap);
        Assert.True(decoded.PeakBuildBytes > decoded.RetainedBytes + input.Length);
    }

    /// <summary>Different wire order and unknown legal fields are accepted without synthesizing absent glyphs.</summary>
    [Fact]
    public void ReorderedAndEmptyRanges()
    {
        byte[] glyph = Glyph(5, new byte[56]);
        byte[] stack = Join(Field(3, glyph), Field(7, 123), Field(2, Encoding.UTF8.GetBytes("0-255")), Field(1, Encoding.UTF8.GetBytes("Font")));
        MapLibreGlyphRange range = MapLibreGlyphDecoder.Decode(Join(Field(9, new byte[] { 255 }), Field(1, stack), Field(10, 1)), "Font", 0, new("glyphs"));
        Assert.Equal(5u, Assert.Single(range.Glyphs).Id);
        Assert.Empty(MapLibreGlyphDecoder.Decode(Document(0, []), "Font", 0, new("glyphs")).Glyphs);
    }

    /// <summary>Known fields require exact wire types, unique identities and complete bitmap dimensions.</summary>
    /// <param name="profile">Malformed fixture selector.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(12)]
    public void RejectsMalformedGlyphs(int profile)
    {
        byte[] valid = Glyph(65, new byte[56]);
        byte[] input = profile switch
        {
            0 => Document(0, [valid, valid]),
            1 => Document(0, [Glyph(256, new byte[56])]),
            2 => Document(0, [Glyph(65, new byte[55])]),
            3 => Document(0, [Glyph(65, [], 1, 0)]),
            4 => Document(0, [Glyph(65, new byte[56], 257)]),
            5 => Document(0, [Join(valid, Field(1, 65))]),
            6 => Document(0, [Join(valid, Field(7, 4097))]),
            7 => Document(0, [Field(1, 65)]),
            8 => Field(1, Join(Field(1, Encoding.UTF8.GetBytes("Font")), Field(2, Encoding.UTF8.GetBytes("0-255")), Field(3, Join(valid, Field(4, new byte[] { 0 }))))),
            9 => Join(Document(0, [valid]), Document(0, [])),
            10 => new byte[] { 10, 100, 0 },
            11 => new byte[] { 11, 12 },
            _ => Field(1, Join(Field(1, new byte[] { 255 }), Field(2, Encoding.UTF8.GetBytes("0-255")))),
        };
        Assert.Throws<InvalidDataException>(() => MapLibreGlyphDecoder.Decode(input, "Font", 0, new("glyphs")));
    }

    /// <summary>Selected font/range identities, scalar ranges and explicit decode budgets cannot silently widen.</summary>
    [Fact]
    public void IdentitiesBudgetsAndStop()
    {
        byte[] input = Document(0, [Glyph(65, new byte[56]), Glyph(66, new byte[56])]);
        MapLibreGlyphRange result = MapLibreGlyphDecoder.Decode(input, "Font", 0, new("glyphs"));
        Assert.Throws<InvalidDataException>(() => MapLibreGlyphDecoder.Decode(input, "Other", 0, new("glyphs")));
        Assert.Throws<InvalidDataException>(() => MapLibreGlyphDecoder.Decode(input, "Font", 256, new("glyphs")));
        Assert.Throws<InvalidDataException>(() => MapLibreGlyphDecoder.Decode(input, "Font", 0, new("glyphs", maxInputBytes: input.Length - 1)));
        Assert.Throws<InvalidDataException>(() => MapLibreGlyphDecoder.Decode(input, "Font", 0, new("glyphs", maxDecodedBytes: 1)));
        Assert.Throws<InvalidDataException>(() => MapLibreGlyphDecoder.Decode(input, "Font", 0, new("glyphs", maxAttributeBytes: 1)));
        Assert.Equal(result.PeakBuildBytes, MapLibreGlyphDecoder.Decode(input, "Font", 0, new("glyphs", maxReservationBytesPerTile: result.PeakBuildBytes)).PeakBuildBytes);
        Assert.Throws<InvalidDataException>(() => MapLibreGlyphDecoder.Decode(new byte[(4 * 1024 * 1024) + 1], "Font", 0, new("glyphs", maxInputBytes: 8 * 1024 * 1024)));
        Assert.Throws<InvalidDataException>(() => MapLibreGlyphDecoder.Decode(input, "Font", 0, new("glyphs", maxFeatures: 1)));
        Assert.Throws<InvalidDataException>(() => MapLibreGlyphDecoder.Decode(input, "Font", 0, new("glyphs", maxVertices: 55)));
        Assert.Throws<InvalidDataException>(() => MapLibreGlyphDecoder.Decode(input, "Font", 0, new("glyphs", maxReservationBytesPerTile: result.PeakBuildBytes - 1)));
        Assert.Throws<InvalidDataException>(() => MapLibreGlyphDecoder.Decode(Document(0, Enumerable.Range(0, 257).Select(index => Glyph((uint)(index % 256), [], 0, 0)).ToArray()), "Font", 0, new("glyphs")));
        foreach (int start in new[] { -256, 1, 0xd800, 0xdf00, 0x110000 })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => MapLibreGlyphDecoder.Decode(input, "Font", start, new("glyphs")));
        }

        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapLibreGlyphDecoder.Decode(input, "Font", 0, new("glyphs"), stop.Token));
    }

    /// <summary>Individual metric overflow and range violations reject even with otherwise valid glyph fields.</summary>
    [Fact]
    public void RejectsMetricOverflow()
    {
        byte[][] glyphs = [Glyph(65, new byte[56], width: uint.MaxValue), Glyph(65, new byte[56], left: 8194), Glyph(65, new byte[56], top: 8194), Glyph(65, new byte[56], advance: 4097)];
        foreach (byte[] glyph in glyphs)
        {
            Assert.Throws<InvalidDataException>(() => MapLibreGlyphDecoder.Decode(Document(0, [glyph]), "Font", 0, new("glyphs")));
        }
    }

    internal static byte[] Document(int start, byte[][] glyphs, string font = "Font")
        => Field(1, Join(new[] { Field(1, Encoding.UTF8.GetBytes(font)), Field(2, Encoding.UTF8.GetBytes(start + "-" + (start + 255))) }.Concat(glyphs.Select(glyph => Field(3, glyph))).ToArray()));

    internal static byte[] Glyph(uint id, byte[] bitmap, uint width = 1, uint height = 2, uint left = 5, uint top = 14, uint advance = 9)
        => Join(Field(1, id), Field(2, bitmap), Field(3, width), Field(4, height), Field(5, left), Field(6, top), Field(7, advance));

    private static byte[] Field(int field, byte[] value) => Join(Varint((ulong)((field << 3) | 2)), Varint((ulong)value.Length), value);

    private static byte[] Field(int field, uint value) => Join(Varint((ulong)(field << 3)), Varint(value));

    private static byte[] Join(params byte[][] values) => values.SelectMany(value => value).ToArray();

    private static byte[] Varint(ulong value)
    {
        var output = new List<byte>();
        do
        {
            byte current = (byte)(value & 127);
            value >>= 7;
            output.Add(value == 0 ? current : (byte)(current | 128));
        }
        while (value != 0);
        return output.ToArray();
    }
}
