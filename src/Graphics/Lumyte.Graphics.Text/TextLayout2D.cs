using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Graphics.Text;

/// <summary>A reusable immutable snapshot of shaped text outlines, independent of fonts and GPU resources.</summary>
public sealed class TextLayout2D
{
    private TextLayout2D(string text, Rect2D bounds, Rect2D advanceBounds, int lineCount, TextDrawing2D[] drawings, int geometryCount)
    {
        Text = text;
        Bounds = bounds;
        AdvanceBounds = advanceBounds;
        LineCount = lineCount;
        Drawings = Array.AsReadOnly(drawings);
        var outlines = new TextGeometry2D[geometryCount];
        int index = 0;
        bool singlePaint = geometryCount > 0 && geometryCount == drawings.Length;
        foreach (TextDrawing2D drawing in drawings)
        {
            if (drawing is TextGeometry2D outline)
            {
                outlines[index++] = outline;
                if (singlePaint && !ReferenceEquals(outline.Paint, outlines[0].Paint))
                {
                    singlePaint = outline.Paint.Root is SolidPaintNode2D solid && outlines[0].Paint.Root is SolidPaintNode2D first && solid.Color == first.Color;
                }
            }
        }

        Geometry = Array.AsReadOnly(outlines);
        if (singlePaint)
        {
            GlyphRun = new(outlines);
        }
    }

    /// <summary>Gets the original plain text.</summary>
    public string Text { get; }

    /// <summary>Gets conservative ink bounds including curve control points and decorations in layout coordinates.</summary>
    public Rect2D Bounds { get; }

    /// <summary>Gets the typographic advance bounds, including whitespace, from the layout engine.</summary>
    public Rect2D AdvanceBounds { get; }

    /// <summary>Gets the number of laid out lines.</summary>
    public int LineCount { get; }

    /// <summary>Gets the ordered immutable glyph and decoration outlines.</summary>
    public IReadOnlyList<TextGeometry2D> Geometry { get; }

    /// <summary>Gets all outlines and vector color paint graphs in paragraph painter order.</summary>
    public IReadOnlyList<TextDrawing2D> Drawings { get; }

    /// <summary>Gets the shared single-paint run, or null for ordered rich text requiring vector fallback.</summary>
    public GlyphRun2D? GlyphRun { get; }

    /// <summary>Copies a layout backend's completed vector output into an independent text snapshot.</summary>
    /// <param name="text">The original plain Unicode text.</param>
    /// <param name="bounds">Conservative finite ink bounds in layout coordinates.</param>
    /// <param name="advanceBounds">Finite typographic bounds, including whitespace.</param>
    /// <param name="lineCount">The nonnegative number of laid out lines.</param>
    /// <param name="drawings">Ordered vector outlines and paint graphs; copied before returning.</param>
    /// <returns>A snapshot independent of the layout backend and its font resources.</returns>
    public static TextLayout2D FromDrawings(string text, Rect2D bounds, Rect2D advanceBounds, int lineCount, IEnumerable<TextDrawing2D> drawings)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(drawings);
        ArgumentOutOfRangeException.ThrowIfNegative(lineCount);
        ValidateBounds(bounds, nameof(bounds));
        ValidateBounds(advanceBounds, nameof(advanceBounds));
        TextDrawing2D[] snapshot = drawings.ToArray();
        int geometryCount = 0;
        foreach (TextDrawing2D drawing in snapshot)
        {
            if (drawing is null)
            {
                throw new ArgumentException("Text drawings must not contain null entries.", nameof(drawings));
            }

            if (drawing is not TextGeometry2D geometry)
            {
                continue;
            }

            geometryCount++;
            ArgumentNullException.ThrowIfNull(geometry.Path);
            ArgumentNullException.ThrowIfNull(geometry.Paint);
            if (geometry.Glyph is not { } glyph)
            {
                continue;
            }

            if (glyph.Shape is null || glyph.Shape.Rule != FillRule2D.NonZero || glyph.Shape.Outline.Segments.Count != geometry.Path.Segments.Count)
            {
                throw new ArgumentException("Shared glyph metadata must match the layout outline.", nameof(drawings));
            }

            // A placement view derives every segment from this exact pair.
            if (geometry.Path.IsPlacementOf(glyph.Shape.Outline, glyph.Transform))
            {
                continue;
            }

            // Validate once at snapshot creation, never while recording or panning.
            for (int index = 0; index < geometry.Path.Segments.Count; index++)
            {
                PathSegment2D local = glyph.Shape.Outline.Segments[index];
                PathSegment2D placed = geometry.Path.Segments[index];
                int points = local.Verb == PathVerb2D.Close ? 0 : local.Verb == PathVerb2D.Cubic ? 3 : local.Verb == PathVerb2D.Quadratic ? 2 : 1;
                if (local.Verb != placed.Verb)
                {
                    throw new ArgumentException("Shared glyph verbs do not match.", nameof(drawings));
                }

                for (int point = 0; point < points; point++)
                {
                    var mapped = System.Numerics.Vector2.Transform(point == 0 ? local.P0 : point == 1 ? local.P1 : local.P2, glyph.Transform);
                    System.Numerics.Vector2 expected = point == 0 ? placed.P0 : point == 1 ? placed.P1 : placed.P2;
                    if (!float.IsFinite(mapped.X) || !float.IsFinite(mapped.Y) || mapped != expected)
                    {
                        throw new ArgumentException("Shared glyph placement does not match the layout outline.", nameof(drawings));
                    }
                }
            }

            System.Numerics.Matrix3x2 matrix = glyph.Transform;
            if (!float.IsFinite(matrix.M11) || !float.IsFinite(matrix.M12) || !float.IsFinite(matrix.M21) || !float.IsFinite(matrix.M22) || !float.IsFinite(matrix.M31) || !float.IsFinite(matrix.M32))
            {
                throw new ArgumentException("Glyph transforms must be finite.", nameof(drawings));
            }
        }

        return new TextLayout2D(text, bounds, advanceBounds, lineCount, snapshot, geometryCount);
    }

    private static void ValidateBounds(Rect2D bounds, string parameterName)
    {
        if (!float.IsFinite(bounds.X) || !float.IsFinite(bounds.Y) || !float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height) || bounds.Width < 0 || bounds.Height < 0)
        {
            throw new ArgumentOutOfRangeException(parameterName, "Text bounds must be finite with nonnegative dimensions.");
        }
    }
}
