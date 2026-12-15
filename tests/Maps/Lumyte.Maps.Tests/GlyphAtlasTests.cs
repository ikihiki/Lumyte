using Lumyte.Graphics.Drawing2D;
using Lumyte.Maps.Mvt;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Deterministic bounded CPU atlas preparation with explicit distance encoding and preserved source metrics.</summary>
public sealed class GlyphAtlasTests
{
    /// <summary>Source order does not affect shelf layout, bitmap bytes or prepared region fingerprints.</summary>
    /// <param name="ratio">Explicit texels per logical pixel.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void PixelsMetricsAndDeterminism(float ratio)
    {
        MapLibreGlyphRange first = Range(0, [GlyphDecoderTests.Glyph(66, Enumerable.Repeat((byte)75, 64).ToArray(), 2, 2), GlyphDecoderTests.Glyph(32, [], 0, 0), GlyphDecoderTests.Glyph(65, Enumerable.Repeat((byte)200, 56).ToArray())]);
        MapLibreGlyphRange second = Range(0x1f600, [GlyphDecoderTests.Glyph(0x1f600, Enumerable.Repeat((byte)100, 56).ToArray())]);
        var ranges = new List<MapLibreGlyphRange> { second, first };
        var encoding = new MapSpriteSdfEncoding(8, 0.75f, 2);
        var atlas = MapLibreGlyphAtlas.Prepare(ranges, 24, 24, encoding, ratio);
        var reordered = MapLibreGlyphAtlas.Prepare([first, second], 24, 24, encoding, ratio);
        Assert.Equal(atlas.Pixels.ToArray(), reordered.Pixels.ToArray());
        Assert.Equal(atlas.Manifest.Fingerprint, reordered.Manifest.Fingerprint);
        Assert.Equal(4, atlas.Glyphs.Count);
        Assert.Equal(3, atlas.Manifest.Entries.Count);
        Assert.Null(atlas.Glyphs[32].Region);
        Assert.Equal(9, atlas.Glyphs[32].Advance);
        Assert.Equal(-3, atlas.Glyphs[65].Left);
        Assert.Equal(7, atlas.Glyphs[65].Top);
        Assert.Equal("g65", atlas.Glyphs[65].Name);
        Assert.Same(encoding, atlas.Encoding);
        Assert.Equal(7 / ratio, atlas.Manifest.Entries["g65"].LogicalWidth);
        Assert.All(atlas.Manifest.Entries.Values, entry => Assert.True(entry.IsSdf));
        foreach ((uint id, byte expected) in new[] { (65u, (byte)200), (66u, (byte)75), (0x1f600u, (byte)100) })
        {
            Rect2D region = atlas.Glyphs[id].Region!.Value;
            for (int y = (int)region.Y; y < region.Y + region.Height; y++)
            {
                for (int x = (int)region.X; x < region.X + region.Width; x++)
                {
                    int offset = ((y * atlas.Width) + x) * 4;
                    Assert.Equal(expected, atlas.Pixels[offset + 3]);
                    Assert.Equal((byte)0, atlas.Pixels[offset]);
                    Assert.Equal((byte)0, atlas.Pixels[offset + 1]);
                    Assert.Equal((byte)0, atlas.Pixels[offset + 2]);
                }
            }

            int outside = ((((int)region.Y - 1) * atlas.Width) + (int)region.X) * 4;
            Assert.Equal((byte)0, atlas.Pixels[outside + 3]);
        }

        ranges.Clear();
        Assert.Equal(24 * 24 * 4, atlas.Pixels.Length);
        Assert.Throws<NotSupportedException>(() => ((IDictionary<uint, MapLibreGlyphAtlasEntry>)atlas.Glyphs).Clear());
        Assert.True(atlas.PreparationBytes > atlas.RetainedBytes);
        Assert.Equal(atlas.PreparationBytes, MapLibreGlyphAtlas.Prepare([first, second], 24, 24, encoding, ratio, atlas.PreparationBytes).PreparationBytes);
        Assert.Throws<InvalidOperationException>(() => MapLibreGlyphAtlas.Prepare([first, second], 24, 24, encoding, ratio, atlas.PreparationBytes - 1));
    }

    /// <summary>Capacity, duplicate ranges/font identities and unsupported declared padding fail without publication.</summary>
    [Fact]
    public void CapacityAndIdentityGuards()
    {
        MapLibreGlyphRange range = Range(0, [GlyphDecoderTests.Glyph(65, new byte[56]), GlyphDecoderTests.Glyph(66, new byte[64], 2, 2)]);
        var encoding = new MapSpriteSdfEncoding(8, 0.75f, 2);
        Assert.Throws<InvalidOperationException>(() => MapLibreGlyphAtlas.Prepare([range], 8, 8, encoding));
        Assert.Throws<InvalidOperationException>(() => MapLibreGlyphAtlas.Prepare([range], 10, 10, encoding));
        var exact = MapLibreGlyphAtlas.Prepare([range], 19, 10, encoding);
        Assert.Equal(2, exact.Manifest.Entries.Count);
        Assert.Throws<ArgumentException>(() => MapLibreGlyphAtlas.Prepare([range, range], 32, 32, encoding));
        Assert.Throws<ArgumentException>(() => MapLibreGlyphAtlas.Prepare([], 32, 32, encoding));
        MapLibreGlyphRange other = Range(256, [], "Other");
        Assert.Throws<ArgumentException>(() => MapLibreGlyphAtlas.Prepare([range, other], 32, 32, encoding));
        Assert.Throws<ArgumentException>(() => MapLibreGlyphAtlas.Prepare(Enumerable.Range(0, 17).Select(index => Range(index * 256, [])), 32, 32, encoding));
        Assert.Throws<ArgumentOutOfRangeException>(() => MapLibreGlyphAtlas.Prepare([range], 3, 32, encoding));
        Assert.Throws<ArgumentOutOfRangeException>(() => MapLibreGlyphAtlas.Prepare([range], 4097, 32, encoding));
        Assert.Throws<ArgumentOutOfRangeException>(() => MapLibreGlyphAtlas.Prepare([range], 32, 32, encoding, float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => MapLibreGlyphAtlas.Prepare([range], 32, 32, new(8, 0.75f, 4)));
        Assert.Throws<InvalidOperationException>(() => MapLibreGlyphAtlas.Prepare([range], 4096, 4096, encoding, maxPreparationBytes: 1024));
    }

    /// <summary>Blank glyphs preserve advance without dummy painted regions; cancellation stops between borrowed ranges.</summary>
    [Fact]
    public void BlankRangesAndStop()
    {
        MapLibreGlyphRange blank = Range(0, [GlyphDecoderTests.Glyph(32, [], 0, 0)]);
        var encoding = new MapSpriteSdfEncoding(8, 0.75f);
        var atlas = MapLibreGlyphAtlas.Prepare([blank], 4, 4, encoding);
        Assert.Empty(atlas.Manifest.Entries);
        Assert.Null(atlas.Glyphs[32].Region);
        Assert.All(atlas.Pixels, value => Assert.Equal((byte)0, value));
        using var stop = new CancellationTokenSource();
        IEnumerable<MapLibreGlyphRange> Ranges()
        {
            yield return blank;
            stop.Cancel();
            yield return Range(256, []);
        }

        Assert.Throws<OperationCanceledException>(() => MapLibreGlyphAtlas.Prepare(Ranges(), 4, 4, encoding, cancellationToken: stop.Token));
    }

    private static MapLibreGlyphRange Range(int start, byte[][] glyphs, string font = "Font")
        => MapLibreGlyphDecoder.Decode(GlyphDecoderTests.Document(start, glyphs, font), font, start, new("glyph-atlas"));
}
