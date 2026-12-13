using System.Buffers.Binary;
using Xunit;

namespace Lumyte.Graphics.Text.Parley.Tests;

/// <summary>Checks Unicode normalization and font snapshots used by range-based MTSDF.</summary>
public sealed class UnicodeMtsdfLayoutTests
{
    /// <summary>Optional and compatibility Latin ligatures become ordinary scalars and combining text becomes NFC.</summary>
    [Fact]
    public void NormalizationProducesIndependentUnicodeSources()
    {
        ParleyTextLayout2D layout;
        using (var engine = new ParleyTextEngine2D())
        {
            string family = TestFonts.Add(engine, "DejaVuSans.ttf");
            layout = engine.CreateDetailedLayout("ffi\ufb01e\u0301", new() { FontFamily = family, NormalizeForMtsdf = true });
        }

        Assert.Equal("ffifi\u00e9", layout.Layout.Text);
        Assert.Equal(6, layout.Layout.Geometry.Count);
        Assert.All(layout.Layout.GlyphRun!.Glyphs, glyph => Assert.NotNull(glyph.Unicode));
        UnicodeGlyphReference2D source = layout.Layout.GlyphRun.Glyphs[0].Unicode!.Value;
        IReadOnlyList<GlyphShape2D?> block = source.Source.LoadRange(0x60, 32);
        Assert.Equal(32, block.Count);
        Assert.True(block.Count(shape => shape is not null) > 20);
        Assert.Same(block, source.Source.LoadRange(0x60, 32));
        Assert.Equal(layout.Layout.GlyphRun.Glyphs[0].Shape.Outline.Segments, block['f' - 0x60]!.Outline.Segments);
    }

    /// <summary>A collection consistently selects its first face in both layout and independent range generation.</summary>
    [Fact]
    public void CollectionFontSnapshotsUseTheSameFace()
    {
        byte[][] fonts = [File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf")), File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "LumyteSampleJapanese.ttf"))];
        byte[] collection = new byte[20 + fonts.Sum(font => (font.Length + 3) & ~3)];
        BinaryPrimitives.WriteUInt32BigEndian(collection, 0x74746366);
        BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(4), 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(8), 2);
        int offset = 20;
        for (int face = 0; face < fonts.Length; face++)
        {
            byte[] font = fonts[face];
            BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(12 + (face * 4)), (uint)offset);
            font.CopyTo(collection, offset);
            int tables = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
            for (int table = 0; table < tables; table++)
            {
                int field = offset + 12 + (table * 16) + 8;
                uint original = BinaryPrimitives.ReadUInt32BigEndian(collection.AsSpan(field));
                BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(field), original + (uint)offset);
            }

            offset += (font.Length + 3) & ~3;
        }

        for (int attempt = 0; attempt < 16; attempt++)
        {
            using var engine = new ParleyTextEngine2D();
            string family = engine.AddFont(collection);
            Assert.Equal("DejaVu Sans", family);
            GlyphPlacement2D glyph = engine.CreateLayout("A", new() { FontFamily = family, NormalizeForMtsdf = true }).GlyphRun!.Glyphs[0];
            UnicodeGlyphReference2D unicode = glyph.Unicode!.Value;
            Assert.Equal(glyph.Shape.Outline.Segments, unicode.Source.LoadRange(64, 32)[1]!.Outline.Segments);
        }
    }

    /// <summary>Mandatory multi-scalar Arabic shaping remains a path input without a fabricated Unicode cell.</summary>
    [Fact]
    public void MandatoryLigaturesRemainPathOnly()
    {
        using var engine = new ParleyTextEngine2D();
        string family = TestFonts.Add(engine, "DejaVuSans.ttf");
        TextLayout2D layout = engine.CreateLayout("\u0644\u0627", new() { FontFamily = family, NormalizeForMtsdf = true });
        Assert.Single(layout.Geometry);
        Assert.Null(layout.GlyphRun!.Glyphs[0].Unicode);
    }

    /// <summary>Normalization never silently changes editing source offsets or repairs malformed UTF-16.</summary>
    [Fact]
    public void EditingAndMalformedTextAreNotSilentlyRewritten()
    {
        using var engine = new ParleyTextEngine2D();
        string family = TestFonts.Add(engine, "DejaVuSans.ttf");
        Assert.Throws<NotSupportedException>(() => engine.CreateLayout("ffi", new() { FontFamily = family, NormalizeForMtsdf = true, IncludeEditingGeometry = true }));
        Assert.Throws<System.Text.EncoderFallbackException>(() => engine.CreateLayout("\ud800", new() { FontFamily = family, NormalizeForMtsdf = true }));
    }
}
