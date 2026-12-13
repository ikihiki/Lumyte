using System.Numerics;
using System.Runtime.CompilerServices;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Graphics.Text;

/// <summary>An immutable sequence of shared glyphs with independent placement and paint.</summary>
public sealed class GlyphRun2D
{
    private readonly ConditionalWeakTable<GlyphRunStyle2D, DrawList2D> _vectors = new();

    /// <summary>Initializes a new instance of the <see cref="GlyphRun2D"/> class.</summary>
    /// <param name="glyphs">The ordered glyph placements.</param>
    /// <param name="paint">Paint in run coordinates.</param>
    public GlyphRun2D(IReadOnlyList<GlyphPlacement2D> glyphs, PaintGraph2D paint)
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        ArgumentNullException.ThrowIfNull(paint);
        if (glyphs.Count > 65536)
        {
            throw new ArgumentOutOfRangeException(nameof(glyphs));
        }

        GlyphPlacement2D[] snapshot = glyphs.ToArray();
        foreach (GlyphPlacement2D glyph in snapshot)
        {
            ArgumentNullException.ThrowIfNull(glyph.Shape);
            TextModelValidation2D.Matrix(glyph.Transform, nameof(glyphs));
        }

        Glyphs = Array.AsReadOnly(snapshot);
        Paint = paint;
    }

    /// <summary>Gets the immutable placement snapshot.</summary>
    public IReadOnlyList<GlyphPlacement2D> Glyphs { get; }

    /// <summary>Gets paint in run coordinates.</summary>
    public PaintGraph2D Paint { get; }

    internal DrawList2D VectorContent(GlyphRunStyle2D style) => _vectors.GetValue(style, effect =>
    {
        var canvas = new Canvas2D();
        canvas.Begin();

        // Bake only the run-local placement, so halo width and paint use run units.
        Path2D[] paths = Glyphs.Select(glyph => TransformOutline(glyph.Shape.Outline, glyph.Transform)).ToArray();
        if (effect.HaloWidth > 0)
        {
            foreach (Path2D path in paths)
            {
                canvas.StrokePath(path, effect.HaloColor, new() { Width = effect.HaloWidth, Join = LineJoin2D.Round });
            }
        }

        for (int index = 0; index < paths.Length; index++)
        {
            canvas.FillPath(paths[index], Paint, Glyphs[index].Shape.Rule);
        }

        return canvas.End();
    });

    private static Path2D TransformOutline(Path2D path, Matrix3x2 transform)
    {
        if (transform == Matrix3x2.Identity)
        {
            return path;
        }

        var builder = new PathBuilder2D();
        foreach (PathSegment2D segment in path.Segments)
        {
            var a = Vector2.Transform(segment.P0, transform);
            var b = Vector2.Transform(segment.P1, transform);
            var c = Vector2.Transform(segment.P2, transform);
            switch (segment.Verb)
            {
                case PathVerb2D.Move: builder.MoveTo(a); break;
                case PathVerb2D.Line: builder.LineTo(a); break;
                case PathVerb2D.Quadratic: builder.QuadraticTo(a, b); break;
                case PathVerb2D.Cubic: builder.CubicTo(a, b, c); break;
                case PathVerb2D.Close: builder.Close(); break;
            }
        }

        return builder.Build(path.OptimizationHints);
    }
}
