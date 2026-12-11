using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Graphics.Text;

/// <summary>Connects immutable text layout snapshots to the ordinary 2D command recorder.</summary>
public static class TextCanvas2DExtensions
{
    /// <summary>Records text-owned glyph geometry as ordinary path commands.</summary>
    /// <param name="canvas">The active recorder.</param>
    /// <param name="run">The text-owned shaped run.</param>
    /// <param name="style">Optional round halo.</param>
    public static void DrawGlyphRun(this DrawingCanvas2D canvas, GlyphRun2D run, GlyphRunStyle2D? style = null)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(run);
        style ??= new();
        style.Validate();
        canvas.DrawContent(run.VectorContent(style));
    }

    /// <summary>Records a retained glyph run, preserving rich text through ordered vector fallback.</summary>
    /// <param name="canvas">The actively recording canvas.</param>
    /// <param name="layout">The independent layout snapshot.</param>
    /// <param name="origin">Additional local offset.</param>
    /// <param name="style">Optional round halo in layout units.</param>
    public static void DrawTextRun(this DrawingCanvas2D canvas, TextLayout2D layout, Vector2 origin = default, GlyphRunStyle2D? style = null)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(layout);
        style?.Validate();
        canvas.Save();
        try
        {
            canvas.Translate(origin);
            if (layout.GlyphRun is { } run)
            {
                canvas.DrawContent(run.VectorContent(style ?? new()));
                return;
            }

            if (style is { HaloWidth: > 0 })
            {
                foreach (TextGeometry2D glyph in layout.Geometry)
                {
                    canvas.StrokePath(glyph.Path, style.HaloColor, new() { Width = style.HaloWidth, Join = LineJoin2D.Round });
                }
            }

            canvas.DrawText(layout);
        }
        finally
        {
            canvas.Restore();
        }
    }

    /// <summary>Records text at a local offset, preserving the canvas state and ordered glyph paints.</summary>
    /// <param name="canvas">An actively recording canvas.</param>
    /// <param name="layout">The reusable text snapshot.</param>
    /// <param name="origin">An additional finite offset from the layout origin.</param>
    public static void DrawText(this DrawingCanvas2D canvas, TextLayout2D layout, Vector2 origin = default)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(layout);
        if (layout.Drawings.Any(drawing => drawing is not TextGeometry2D and not TextPaintGeometry2D))
        {
            throw new NotSupportedException("Text drawings must contain vector outlines or paint graphs.");
        }

        if (!float.IsFinite(origin.X) || !float.IsFinite(origin.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(origin));
        }

        canvas.Save();
        try
        {
            canvas.Translate(origin);
            foreach (TextDrawing2D drawing in layout.Drawings)
            {
                switch (drawing)
                {
                    case TextGeometry2D geometry:
                        canvas.FillPath(geometry.Path, geometry.Paint);
                        break;
                    case TextPaintGeometry2D geometry:
                        canvas.FillRect(geometry.Bounds, geometry.Paint);
                        break;
                    default:
                        throw new NotSupportedException("This text drawing is not a vector outline or paint graph.");
                }
            }
        }
        finally
        {
            canvas.Restore();
        }
    }
}
