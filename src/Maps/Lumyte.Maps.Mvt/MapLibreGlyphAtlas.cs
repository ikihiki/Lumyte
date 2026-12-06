using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps.Mvt;

/// <summary>Bounded CPU RGBA8 alpha-distance atlas with explicit encoding, compatible with existing prepared sprite owners.</summary>
public sealed class MapLibreGlyphAtlas
{
    private MapLibreGlyphAtlas(string fontStack, int width, int height, float pixelRatio, byte[] pixels, Dictionary<uint, MapLibreGlyphAtlasEntry> glyphs, MapLibreSpriteManifest manifest, MapSpriteSdfEncoding encoding, long retainedBytes, long preparationBytes)
    {
        FontStack = fontStack;
        Width = width;
        Height = height;
        PixelRatio = pixelRatio;
        Pixels = ImmutableCollectionsMarshal.AsImmutableArray(pixels);
        Glyphs = new ReadOnlyDictionary<uint, MapLibreGlyphAtlasEntry>(glyphs);
        Manifest = manifest;
        Encoding = encoding;
        RetainedBytes = retainedBytes;
        PreparationBytes = preparationBytes;
    }

    /// <summary>Gets the exact shared font-stack identity.</summary>
    public string FontStack { get; }

    /// <summary>Gets atlas width in source texels.</summary>
    public int Width { get; }

    /// <summary>Gets atlas height in source texels.</summary>
    public int Height { get; }

    /// <summary>Gets source texels per logical pixel, explicitly supplied by the caller.</summary>
    public float PixelRatio { get; }

    /// <summary>Gets tightly packed raw-linear RGBA8; glyph bytes occupy alpha and RGB remains zero.</summary>
    public ImmutableArray<byte> Pixels { get; }

    /// <summary>Gets copied metrics for bitmap and blank glyphs; no source bitmap/range references are retained.</summary>
    public IReadOnlyDictionary<uint, MapLibreGlyphAtlasEntry> Glyphs { get; }

    /// <summary>Gets prepared all-SDF sprite regions; blank glyphs are absent from this rendering catalog.</summary>
    public MapLibreSpriteManifest Manifest { get; }

    /// <summary>Gets the caller-verified distance range/contour/padding; no encoding is guessed from glyph bytes.</summary>
    public MapSpriteSdfEncoding Encoding { get; }

    /// <summary>Gets conservative output pixels/metrics/manifest charges, excluding caller-owned ranges and GPU resources.</summary>
    public long RetainedBytes { get; }

    /// <summary>Gets cumulative conservative preparation charges including bounded metadata/serialization scratch.</summary>
    public long PreparationBytes { get; }

    /// <summary>Packs one font stack into a deterministic bounded shelf atlas before any native allocation or upload.</summary>
    /// <param name="ranges">One to16 unique Unicode ranges, at most4096 glyphs total; borrowed only during preparation.</param>
    /// <param name="width">Atlas width from4 to4096 texels.</param>
    /// <param name="height">Atlas height from4 to4096 texels.</param>
    /// <param name="encoding">Application-verified alpha-distance profile; outward padding cannot exceed the protocol border3.</param>
    /// <param name="pixelRatio">Finite positive texels per logical pixel, at most8.</param>
    /// <param name="maxPreparationBytes">Positive pixels plus cumulative metadata/scratch charge cap; source snapshots remain separately host-budgeted.</param>
    /// <param name="cancellationToken">Preparation stop signal checked between ranges, glyphs and bitmap rows.</param>
    /// <returns>Immutable CPU pixels and existing-owner-compatible manifest; no upload or resource ownership transfer.</returns>
    public static MapLibreGlyphAtlas Prepare(IEnumerable<MapLibreGlyphRange> ranges, int width, int height, MapSpriteSdfEncoding encoding, float pixelRatio = 1, long maxPreparationBytes = 64 * 1024 * 1024, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ranges);
        ArgumentNullException.ThrowIfNull(encoding);
        if (width is < 4 or > 4096 || height is < 4 or > 4096 || !float.IsFinite(pixelRatio) || pixelRatio <= 0 || pixelRatio > 8 || maxPreparationBytes <= 0 || encoding.HaloPadding > 3)
        {
            throw new ArgumentOutOfRangeException(nameof(width));
        }

        cancellationToken.ThrowIfCancellationRequested();
        int imageBytes = checked(width * height * 4);
        long charge = 8192L + imageBytes;
        RequireBudget(charge, maxPreparationBytes);
        string? font = null;
        var starts = new HashSet<int>();
        var source = new List<MapLibreGlyph>();
        foreach (MapLibreGlyphRange range in ranges)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(range);
            if (starts.Count == 16 || !starts.Add(range.Start) || (font is not null && font != range.FontStack))
            {
                throw new ArgumentException("Atlas preparation requires one font stack and at most16 unique ranges.");
            }

            if (font is null)
            {
                font = range.FontStack;
                charge += 2L * font.Length;
                RequireBudget(charge, maxPreparationBytes);
            }

            foreach (MapLibreGlyph glyph in range.Glyphs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (source.Count == 4096)
                {
                    throw new ArgumentException("Atlas glyph capacity exceeded.");
                }

                charge += 8192;
                RequireBudget(charge, maxPreparationBytes);
                source.Add(glyph);
            }
        }

        if (font is null)
        {
            throw new ArgumentException("At least one explicit glyph range is required.");
        }

        source.Sort(static (a, b) => a.Id.CompareTo(b.Id));
        var entries = new Dictionary<uint, MapLibreGlyphAtlasEntry>();
        int x = 0;
        int y = 0;
        int rowHeight = 0;
        foreach (MapLibreGlyph glyph in source)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Rect2D? region = null;
            if (glyph.Bitmap.Length != 0)
            {
                int w = glyph.Width + 6;
                int h = glyph.Height + 6;
                if (w + 2 > width || h + 2 > height)
                {
                    throw new InvalidOperationException("A glyph plus its isolation gutter cannot fit the atlas.");
                }

                if (x + w + 2 > width)
                {
                    x = 0;
                    y += rowHeight;
                    rowHeight = 0;
                }

                if (y + h + 2 > height)
                {
                    throw new InvalidOperationException("Glyph atlas shelf capacity exceeded.");
                }

                region = new(x + 1, y + 1, w, h);
                x += w + 2;
                rowHeight = Math.Max(rowHeight, h + 2);
            }

            string name = "g" + glyph.Id.ToString(CultureInfo.InvariantCulture);
            if (!entries.TryAdd(glyph.Id, new(glyph.Id, name, region, glyph.Width, glyph.Height, glyph.Left, glyph.Top, glyph.Advance)))
            {
                throw new ArgumentException("Duplicate glyph identity.");
            }
        }

        // Capacity and placement are validated before the large pixel allocation.
        byte[] pixels = new byte[imageBytes];
        foreach (MapLibreGlyph glyph in source)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entries[glyph.Id].Region is not { } region)
            {
                continue;
            }

            int w = (int)region.Width;
            int h = (int)region.Height;
            ReadOnlySpan<byte> bitmap = glyph.Bitmap.AsSpan();
            for (int row = 0; row < h; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int target = ((((int)region.Y + row) * width) + (int)region.X) * 4;
                for (int column = 0; column < w; column++)
                {
                    pixels[target + (column * 4) + 3] = bitmap[(row * w) + column];
                }
            }
        }

        string json = ManifestJson(entries.Values, pixelRatio, cancellationToken);
        var manifest = MapLibreSpriteManifest.Parse(json, width, height, maxMetadataBytes: charge - imageBytes, maxImageBytes: imageBytes, cancellationToken: cancellationToken);
        long retained = imageBytes + 4096L + (2L * font.Length) + (1024L * entries.Count) + manifest.EstimatedMetadataBytes;
        RequireBudget(retained, maxPreparationBytes);
        cancellationToken.ThrowIfCancellationRequested();
        return new(font, width, height, pixelRatio, pixels, entries, manifest, encoding, retained, Math.Max(retained, charge));
    }

    private static void RequireBudget(long bytes, long limit)
    {
        if (bytes > limit)
        {
            throw new InvalidOperationException("Glyph atlas preparation capacity exceeded.");
        }
    }

    private static string ManifestJson(IEnumerable<MapLibreGlyphAtlasEntry> entries, float ratio, CancellationToken token)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (MapLibreGlyphAtlasEntry entry in entries)
            {
                token.ThrowIfCancellationRequested();
                if (entry.Region is not { } region)
                {
                    continue;
                }

                writer.WriteStartObject(entry.Name);
                writer.WriteNumber("x", (int)region.X);
                writer.WriteNumber("y", (int)region.Y);
                writer.WriteNumber("width", (int)region.Width);
                writer.WriteNumber("height", (int)region.Height);
                writer.WriteNumber("pixelRatio", ratio);
                writer.WriteBoolean("sdf", true);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
}
