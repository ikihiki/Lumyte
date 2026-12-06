using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Bounded owned-outline to true alpha-distance atlas, retaining shaped positions without retaining fonts or outline snapshots.</summary>
public sealed class MapLibreTextDistanceAtlas
{
    private readonly IReadOnlyList<TextEntry> _texts;
    private readonly string[] _fonts;
    private readonly float _size;
    private readonly MapLibreTextLayoutOptions _layout;

    private MapLibreTextDistanceAtlas(MapLibreTextCatalog source, MapTextDistanceAtlasOptions options, byte[] pixels, MapLibreSpriteManifest manifest, TextEntry[] texts, MapSpriteSdfEncoding encoding, long bytes)
    {
        Width = options.Width;
        Height = options.Height;
        Pixels = ImmutableCollectionsMarshal.AsImmutableArray(pixels);
        Manifest = manifest;
        Encoding = encoding;
        _texts = Array.AsReadOnly(texts);
        _fonts = source.Fonts.ToArray();
        _size = source.Size;
        _layout = source.LayoutOptions;
        PreparationBytes = bytes;
    }

    /// <summary>Gets raw-linear RGBA8 width.</summary>
    public int Width { get; }

    /// <summary>Gets raw-linear RGBA8 height.</summary>
    public int Height { get; }

    /// <summary>Gets tight RGBA8 with zero RGB and owned-generator true distance in alpha.</summary>
    public ImmutableArray<byte> Pixels { get; }

    /// <summary>Gets the existing-owner-compatible field manifest.</summary>
    public MapLibreSpriteManifest Manifest { get; }

    /// <summary>Gets the known owned-generator alpha profile; no remote bitmap encoding is inferred.</summary>
    public MapSpriteSdfEncoding Encoding { get; }

    /// <summary>Gets the copied text count.</summary>
    public int TextCount => _texts.Count;

    /// <summary>Gets the generated field count.</summary>
    public int FieldCount => Manifest.Entries.Count;

    /// <summary>Gets cumulative conservative generation/output/metadata charges, not process RSS or source/font/GPU residency.</summary>
    public long PreparationBytes { get; }

    /// <summary>Converts an externally prepared outline catalog through Lumyte's existing managed MTSDF generator.</summary>
    /// <param name="source">At most4096 shaped text outlines; typed field catalogs cannot be converted again.</param>
    /// <param name="options">Explicit capacity/resolution/distance/generator scratch limits.</param>
    /// <param name="cancellationToken">Stop signal checked between bounded generator calls and copy rows.</param>
    /// <returns>Immutable CPU fields with copied shaped placement; no native allocation, upload or font retention.</returns>
    public static MapLibreTextDistanceAtlas Prepare(MapLibreTextCatalog source, MapTextDistanceAtlasOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        if (source.GlyphRuns is not null)
        {
            throw new NotSupportedException("Distance-field preparation requires original outlines, not already bound glyph quads.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        int imageBytes = checked(options.Width * options.Height * 4);
        long bytes = 65536L + imageBytes + source.Fonts.Sum(font => 64L + (2L * font.Length));
        CheckBudget(bytes, options);
        var plans = new List<FieldPlan>();
        var texts = new List<TextEntry>();
        int x = 0;
        int y = 0;
        int row = 0;
        foreach ((string text, TextLayout2D layout) in source.Layouts.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            ValidateBounds(layout.Bounds);
            ValidateBounds(layout.AdvanceBounds);
            if (layout.LineCount is < 1 or > 256 || layout.Drawings.Any(drawing => drawing is not TextGeometry2D))
            {
                throw new NotSupportedException("Owned field preparation requires bounded outline-only paragraphs.");
            }

            bytes += 1024 + (2L * text.Length);
            CheckBudget(bytes, options);
            var item = new TextEntry(text, layout.Bounds, layout.AdvanceBounds, layout.LineCount, new List<FieldEntry>());
            texts.Add(item);
            foreach (TextGeometry2D geometry in layout.Geometry)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!geometry.Path.Segments.Any(segment => segment.Verb is PathVerb2D.Line or PathVerb2D.Quadratic or PathVerb2D.Cubic))
                {
                    continue;
                }

                if (plans.Count == 4096 || geometry.Path.Segments.Count > 4096)
                {
                    throw new NotSupportedException("Owned field outline count or segment capacity exceeded.");
                }

                (int w, int h, Rect2D ink, Rect2D plane) = FieldCapacity(geometry.Path, options);
                if (ink.Width <= 0 || ink.Height <= 0)
                {
                    continue;
                }

                if (ink.X < layout.Bounds.X || ink.Y < layout.Bounds.Y || ink.X + ink.Width > layout.Bounds.X + layout.Bounds.Width || ink.Y + ink.Height > layout.Bounds.Y + layout.Bounds.Height)
                {
                    throw new ArgumentException("Source layout bounds must conservatively contain its outline control bounds.");
                }

                item.Padded = Union(item.Padded, plane);
                ValidateBounds(item.Padded);
                bytes = checked(bytes + 4096 + (8192L * geometry.Path.Segments.Count) + (128L * w * h));
                CheckBudget(bytes, options);
                if (w + 2 > options.Width || h + 2 > options.Height)
                {
                    throw new InvalidOperationException("Reserved field plus gutter cannot fit the atlas.");
                }

                if (x + w + 2 > options.Width)
                {
                    x = 0;
                    y += row;
                    row = 0;
                }

                if (y + h + 2 > options.Height)
                {
                    throw new InvalidOperationException("Owned field atlas shelf capacity exceeded.");
                }

                string name = "f" + plans.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                plans.Add(new(item, geometry.Path, name, x + 1, y + 1, w, h, ink));
                x += w + 2;
                row = Math.Max(row, h + 2);
            }
        }

        // All conservative image/segment/shelf reservations precede generator and pixel allocations.
        byte[] pixels = new byte[imageBytes];
        foreach (FieldPlan plan in plans)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DistanceFieldImage2D image = DistanceFieldGenerator2D.Generate(plan.Path, options.PixelsPerUnit, options.DistanceRange, DistanceFieldMode2D.Mtsdf, options.MaxFieldDimension);
            cancellationToken.ThrowIfCancellationRequested();
            if (image.Width > plan.Width || image.Height > plan.Height || image.Mode != DistanceFieldMode2D.Mtsdf)
            {
                throw new InvalidOperationException("Owned generator output exceeded the preflight field reservation.");
            }

            ValidateBounds(image.PlaneBounds);
            var region = new Rect2D(plan.X, plan.Y, image.Width, image.Height);
            plan.Text.Fields.Add(new(plan.Name, region, image.PlaneBounds, plan.Ink));
            for (int scan = 0; scan < image.Height; scan++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ReadOnlySpan<byte> input = image.Pixels.Span.Slice(scan * image.Width * 4, image.Width * 4);
                int target = (((plan.Y + scan) * options.Width) + plan.X) * 4;
                for (int column = 0; column < image.Width; column++)
                {
                    pixels[target + (column * 4) + 3] = input[(column * 4) + 3];
                }
            }
        }

        string json = ManifestJson(texts, options.PixelsPerUnit, cancellationToken);
        var manifest = MapLibreSpriteManifest.Parse(json, options.Width, options.Height, maxMetadataBytes: Math.Max(512, bytes - imageBytes), maxImageBytes: imageBytes, cancellationToken: cancellationToken);
        var encoding = new MapSpriteSdfEncoding(options.DistanceRange, 0.5f, Math.Max(0, (options.DistanceRange / 2) - 1));
        cancellationToken.ThrowIfCancellationRequested();
        return new(source, options, pixels, manifest, texts.ToArray(), encoding, bytes);
    }

    /// <summary>Binds an already uploaded/pinned atlas to automatically positioned glyph-run text catalogs.</summary>
    /// <param name="sprites">Borrowed existing-owner descriptors, pinned through consuming completion.</param>
    /// <param name="prefix">Optional exact prepared-catalog namespace prefix, including any colon.</param>
    /// <param name="maxSnapshotBytes">Independent run/catalog snapshot reservation; GPU and CPU atlas storage are separately budgeted.</param>
    /// <param name="cancellationToken">Preparation stop signal.</param>
    /// <returns>A text catalog preserving original shaping metadata and generated field placement.</returns>
    public MapLibreTextCatalog Bind(IReadOnlyDictionary<string, MapPreparedSprite> sprites, string prefix = "", long maxSnapshotBytes = 64 * 1024 * 1024, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sprites);
        ArgumentNullException.ThrowIfNull(prefix);
        if (prefix.Length > 256 || maxSnapshotBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(prefix));
        }

        cancellationToken.ThrowIfCancellationRequested();
        long bytes = 4096;
        foreach (string font in _fonts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bytes = checked(bytes + 64 + (2L * font.Length));
        }

        // Admit the complete batch before consulting borrowed resources or constructing any run.
        foreach (TextEntry text in _texts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bytes = checked(bytes + 8192 + (4L * text.Text.Length) + (8192L * text.Fields.Count));
        }

        if (bytes > maxSnapshotBytes)
        {
            throw new InvalidOperationException("Owned field binding reservation exceeded before run construction.");
        }

        var runs = new Dictionary<string, MapPreparedGlyphRun>(StringComparer.Ordinal);
        foreach (TextEntry text in _texts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var positioned = new List<MapPreparedGlyphPlacement>(text.Fields.Count);
            foreach (FieldEntry field in text.Fields)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!sprites.TryGetValue(prefix + field.Name, out MapPreparedSprite? sprite) || sprite.SdfEncoding is not { } profile || sprite.Entry.Region != field.Region || sprite.Entry.PixelRatio != Manifest.Entries[field.Name].PixelRatio || profile.DistanceRange != Encoding.DistanceRange || profile.Contour != Encoding.Contour || profile.HaloPadding > Encoding.HaloPadding)
                {
                    throw new ArgumentException("Uploaded field region/resolution/encoding does not match this CPU atlas.");
                }

                positioned.Add(new(sprite, new Vector2(field.Plane.X, field.Plane.Y), field.Ink));
            }

            var run = MapPreparedGlyphRun.Prepare(text.Text, positioned, text.Bounds, text.Advance, text.LineCount, maxSnapshotBytes, cancellationToken);
            runs.Add(text.Text, run);
        }

        return MapLibreTextCatalog.FromGlyphRuns(runs, _fonts, _size, _layout, maxSnapshotBytes, cancellationToken);
    }

    private static void CheckBudget(long bytes, MapTextDistanceAtlasOptions options)
    {
        if (bytes > options.MaxPreparationBytes)
        {
            throw new InvalidOperationException("Owned distance-field generation reservation exceeded.");
        }
    }

    private static void ValidateBounds(Rect2D value)
    {
        if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Width) || !float.IsFinite(value.Height) || value.Width < 0 || value.Height < 0 || value.Width > 65536 || value.Height > 65536 || Math.Abs(value.X) > 65536 || Math.Abs(value.Y) > 65536 || Math.Abs((double)value.X + value.Width) > 65536 || Math.Abs((double)value.Y + value.Height) > 65536)
        {
            throw new ArgumentException("Owned text field bounds exceed finite logical preparation limits.");
        }
    }

    private static (int Width, int Height, Rect2D Ink, Rect2D Plane) FieldCapacity(Path2D path, MapTextDistanceAtlasOptions options)
    {
        double minX = double.PositiveInfinity;
        double minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double maxY = double.NegativeInfinity;
        void Include(Vector2 point)
        {
            minX = Math.Min(minX, point.X);
            minY = Math.Min(minY, point.Y);
            maxX = Math.Max(maxX, point.X);
            maxY = Math.Max(maxY, point.Y);
        }

        foreach (PathSegment2D segment in path.Segments)
        {
            if (segment.Verb == PathVerb2D.Close)
            {
                continue;
            }

            Include(segment.P0);
            if (segment.Verb is PathVerb2D.Quadratic or PathVerb2D.Cubic)
            {
                Include(segment.P1);
            }

            if (segment.Verb == PathVerb2D.Cubic)
            {
                Include(segment.P2);
            }
        }

        double padding = Math.Ceiling(options.DistanceRange / 2d) + 2;
        double left = Math.Floor(minX * options.PixelsPerUnit) - padding;
        double top = Math.Floor(minY * options.PixelsPerUnit) - padding;
        double right = Math.Ceiling(maxX * options.PixelsPerUnit) + padding;
        double bottom = Math.Ceiling(maxY * options.PixelsPerUnit) + padding;
        double width = right - left;
        double height = bottom - top;
        if (!double.IsFinite(width) || !double.IsFinite(height) || width < 1 || height < 1 || width > options.MaxFieldDimension || height > options.MaxFieldDimension || width * height > 4 * 1024 * 1024)
        {
            throw new InvalidOperationException("Conservative owned field dimensions exceed the configured generator cap.");
        }

        var plane = new Rect2D((float)(left / options.PixelsPerUnit), (float)(top / options.PixelsPerUnit), (float)(width / options.PixelsPerUnit), (float)(height / options.PixelsPerUnit));
        var ink = new Rect2D((float)minX, (float)minY, (float)(maxX - minX), (float)(maxY - minY));
        ValidateBounds(plane);
        ValidateBounds(ink);
        return ((int)width, (int)height, ink, plane);
    }

    private static Rect2D Union(Rect2D first, Rect2D second)
    {
        float x = Math.Min(first.X, second.X);
        float y = Math.Min(first.Y, second.Y);
        return new(x, y, Math.Max(first.X + first.Width, second.X + second.Width) - x, Math.Max(first.Y + first.Height, second.Y + second.Height) - y);
    }

    private static string ManifestJson(IEnumerable<TextEntry> texts, float ratio, CancellationToken token)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (TextEntry text in texts)
            {
                foreach (FieldEntry field in text.Fields)
                {
                    token.ThrowIfCancellationRequested();
                    writer.WriteStartObject(field.Name);
                    writer.WriteNumber("x", (int)field.Region.X);
                    writer.WriteNumber("y", (int)field.Region.Y);
                    writer.WriteNumber("width", (int)field.Region.Width);
                    writer.WriteNumber("height", (int)field.Region.Height);
                    writer.WriteNumber("pixelRatio", ratio);
                    writer.WriteBoolean("sdf", true);
                    writer.WriteEndObject();
                }
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private sealed record FieldPlan(TextEntry Text, Path2D Path, string Name, int X, int Y, int Width, int Height, Rect2D Ink);

    private sealed record FieldEntry(string Name, Rect2D Region, Rect2D Plane, Rect2D Ink);

    private sealed class TextEntry(string text, Rect2D bounds, Rect2D advance, int lineCount, List<FieldEntry> fields)
    {
        internal string Text { get; } = text;

        internal Rect2D Bounds { get; } = bounds;

        internal Rect2D Padded { get; set; } = bounds;

        internal Rect2D Advance { get; } = advance;

        internal int LineCount { get; } = lineCount;

        internal List<FieldEntry> Fields { get; } = fields;
    }
}
