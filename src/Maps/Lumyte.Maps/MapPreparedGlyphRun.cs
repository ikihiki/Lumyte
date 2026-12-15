using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Immutable externally shaped/positioned glyph quads with explicit borrowed distance-field bindings.</summary>
public sealed class MapPreparedGlyphRun
{
    private MapPreparedGlyphRun(TextLayout2D layout, Binding[] bindings, long bytes, Rect2D paddedBounds)
    {
        Layout = layout;
        Bindings = Array.AsReadOnly(bindings);
        PreparationBytes = bytes;
        PaddedBounds = paddedBounds;
    }

    /// <summary>Gets the exact bounded text lookup key; no shaping is performed from it.</summary>
    public string Text => Layout.Text;

    /// <summary>Gets the caller-supplied layout/ink bounds used for anchoring.</summary>
    public Rect2D Bounds => Layout.Bounds;

    /// <summary>Gets full padded resource geometry bounds, independently of the layout anchor.</summary>
    public Rect2D PaddedBounds { get; }

    /// <summary>Gets the caller's typographic advance rectangle, including omitted blank glyphs.</summary>
    public Rect2D AdvanceBounds => Layout.AdvanceBounds;

    /// <summary>Gets the caller-declared line count.</summary>
    public int LineCount => Layout.LineCount;

    /// <summary>Gets the number of nonblank glyph quads.</summary>
    public int GlyphCount => Bindings.Count;

    /// <summary>Gets conservative cumulative managed snapshot/binding preparation charges, excluding borrowed GPU storage.</summary>
    public long PreparationBytes { get; }

    internal TextLayout2D Layout { get; }

    internal IReadOnlyList<Binding> Bindings { get; }

    /// <summary>Copies an explicitly positioned run outside recording without interpreting text as a shaping instruction.</summary>
    /// <param name="text">Nonempty exact lookup key, at most16384 UTF16 units.</param>
    /// <param name="glyphs">At most4096 nonblank SDF glyph placements; blank advances belong in advanceBounds.</param>
    /// <param name="bounds">Finite layout bounds containing every declared ink rectangle (or full quad by default), with components and endpoints within65536.</param>
    /// <param name="advanceBounds">Finite nonnegative typographic rectangle, independently supplied by the caller.</param>
    /// <param name="lineCount">Declared line count from1 to256; line placement later requires one.</param>
    /// <param name="maxPreparationBytes">Positive cumulative paths/geometry/binding budget, excluding GPU owners.</param>
    /// <param name="cancellationToken">Preparation stop signal, checked per glyph and before publication.</param>
    /// <returns>Snapshot borrowing only verified prepared fields; no fonts, HTTP, upload or implicit advance placement.</returns>
    public static MapPreparedGlyphRun Prepare(string text, IEnumerable<MapPreparedGlyphPlacement> glyphs, Rect2D bounds, Rect2D advanceBounds, int lineCount = 1, long maxPreparationBytes = 32 * 1024 * 1024, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentNullException.ThrowIfNull(glyphs);
        if (text.Length > 16384 || !ValidRect(bounds) || !ValidRect(advanceBounds) || lineCount is < 1 or > 256 || maxPreparationBytes <= 0)
        {
            throw new ArgumentException("Prepared glyph run text/rectangle/line/budget limits exceeded.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        long bytes = 4096L + (2L * text.Length);
        if (bytes > maxPreparationBytes)
        {
            throw new InvalidOperationException("Glyph run base reservation exceeded.");
        }

        Rect2D paddedBounds = bounds;
        var bindings = new List<Binding>();
        var drawings = new List<TextDrawing2D>();
        foreach (MapPreparedGlyphPlacement glyph in glyphs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(glyph.Sprite);
            if (bindings.Count == 4096 || glyph.Sprite.SdfEncoding is null)
            {
                throw new NotSupportedException("Glyph runs require at most4096 explicitly encoded nonblank field sprites.");
            }

            float width = glyph.Sprite.Entry.LogicalWidth;
            float height = glyph.Sprite.Entry.LogicalHeight;
            var rect = new Rect2D(glyph.Origin.X, glyph.Origin.Y, width, height);
            Rect2D ink = glyph.InkBounds ?? rect;
            if (!ValidRect(rect) || !ValidRect(ink) || ink.Width <= 0 || ink.Height <= 0 || ink.X < bounds.X || ink.Y < bounds.Y || ink.X + ink.Width > bounds.X + bounds.Width || ink.Y + ink.Height > bounds.Y + bounds.Height)
            {
                throw new ArgumentException("Glyph padded quad must lie within declared finite run bounds.");
            }

            float left = Math.Min(paddedBounds.X, rect.X);
            float top = Math.Min(paddedBounds.Y, rect.Y);
            paddedBounds = new(left, top, Math.Max(paddedBounds.X + paddedBounds.Width, rect.X + rect.Width) - left, Math.Max(paddedBounds.Y + paddedBounds.Height, rect.Y + rect.Height) - top);
            if (!ValidRect(paddedBounds))
            {
                throw new ArgumentException("Glyph resource padding exceeds finite preparation bounds.");
            }

            bytes += 4096;
            if (bytes > maxPreparationBytes)
            {
                throw new InvalidOperationException("Glyph run path/binding reservation exceeded.");
            }

            Path2D local = Rectangle(new(0, 0, width, height));
            Path2D positioned = Rectangle(ink);
            var geometry = new TextGeometry2D(positioned, PaintGraph2D.Solid(new(0, 0, 0, 1)));
            bindings.Add(new(geometry, glyph.Sprite, glyph.Origin, local));
            drawings.Add(geometry);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var layout = TextLayout2D.FromDrawings(text, bounds, advanceBounds, lineCount, drawings);
        return new(layout, bindings.ToArray(), bytes, paddedBounds);
    }

    private static bool ValidRect(Rect2D value)
        => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Width) && float.IsFinite(value.Height) && value.Width >= 0 && value.Height >= 0 && value.Width <= 65536 && value.Height <= 65536
            && Math.Abs(value.X) <= 65536 && Math.Abs(value.Y) <= 65536 && Math.Abs((double)value.X + value.Width) <= 65536 && Math.Abs((double)value.Y + value.Height) <= 65536;

    private static Path2D Rectangle(Rect2D value)
    {
        var builder = new PathBuilder2D();
        builder.MoveTo(new(value.X, value.Y));
        builder.LineTo(new(value.X + value.Width, value.Y));
        builder.LineTo(new(value.X + value.Width, value.Y + value.Height));
        builder.LineTo(new(value.X, value.Y + value.Height));
        builder.Close();
        return builder.Build();
    }

    internal sealed record Binding(TextGeometry2D Geometry, MapPreparedSprite Sprite, Vector2 Origin, Path2D LocalPath);
}
