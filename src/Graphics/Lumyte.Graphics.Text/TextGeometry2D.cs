using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Graphics.Text;

/// <summary>An immutable filled glyph or decoration in layout coordinates.</summary>
/// <param name="Path">The closed outline, using the nonzero fill rule.</param>
/// <param name="Paint">The immutable paint in layout coordinates.</param>
public sealed record TextGeometry2D(Path2D Path, PaintGraph2D Paint) : TextDrawing2D
{
    /// <summary>Gets optional shared local geometry and its local-to-layout placement.</summary>
    public GlyphPlacement2D? Glyph { get; init; }

    /// <summary>Places a shared nonzero outline, retaining its local data for axis-aligned text.</summary>
    /// <param name="glyph">The local shape and its finite placement.</param>
    /// <param name="paint">The paint in layout coordinates.</param>
    /// <returns>An immutable geometry with layout-space bounds and segments.</returns>
    public static TextGeometry2D FromGlyph(GlyphPlacement2D glyph, PaintGraph2D paint)
    {
        ArgumentNullException.ThrowIfNull(glyph.Shape);
        ArgumentNullException.ThrowIfNull(paint);
        TextModelValidation2D.Matrix(glyph.Transform, nameof(glyph));
        if (glyph.Shape.Rule != FillRule2D.NonZero)
        {
            throw new ArgumentException("Text geometry requires a nonzero glyph outline.", nameof(glyph));
        }

        Path2D outline = glyph.Shape.Outline;
        Path2D path = outline.TryPlace(glyph.Transform) ?? GlyphRun2D.TransformOutline(outline, glyph.Transform);
        return new(path, paint) { Glyph = glyph };
    }
}
