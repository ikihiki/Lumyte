using System.Numerics;
using System.Runtime.CompilerServices;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Graphics.Text;

/// <summary>An immutable sequence of shared glyphs with independent placement and paint.</summary>
public sealed class GlyphRun2D
{
    private static readonly ConditionalWeakTable<Path2D, GlyphShape2D> _glyphShapes = new();

    private ConditionalWeakTable<GlyphRunStyle2D, DrawList2D>? _vectors;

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

    // TextLayout2D already checked the outlines and transforms. Build the one
    // owned placement array directly from its nonempty, single-paint snapshot.
    internal GlyphRun2D(TextGeometry2D[] geometry)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(geometry.Length, 65536);
        var glyphs = new GlyphPlacement2D[geometry.Length];
        for (int i = 0; i < geometry.Length; i++)
        {
            TextGeometry2D item = geometry[i];
            glyphs[i] = item.Glyph ?? new GlyphPlacement2D(_glyphShapes.GetValue(item.Path, static path => new(path)), Matrix3x2.Identity);
        }

        Glyphs = Array.AsReadOnly(glyphs);
        Paint = geometry[0].Paint;
    }

    /// <summary>Gets the immutable placement snapshot.</summary>
    public IReadOnlyList<GlyphPlacement2D> Glyphs { get; }

    /// <summary>Gets paint in run coordinates.</summary>
    public PaintGraph2D Paint { get; }

    internal static Path2D TransformOutline(Path2D path, Matrix3x2 transform)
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

    internal DrawList2D VectorContent(GlyphRunStyle2D style)
        => LazyInitializer.EnsureInitialized(ref _vectors, static () => new ConditionalWeakTable<GlyphRunStyle2D, DrawList2D>()).GetValue(style, BuildVectorContent);

    private DrawList2D BuildVectorContent(GlyphRunStyle2D effect)
    {
        var canvas = new Canvas2D();
        canvas.Begin();

        // Bake only the run-local placement, so halo width and paint use run units.
        var paths = new Path2D[Glyphs.Count];
        StrokeStyle2D? halo = effect.HaloWidth > 0 ? new() { Width = effect.HaloWidth, Join = LineJoin2D.Round } : null;
        for (int i = 0; i < paths.Length; i++)
        {
            GlyphPlacement2D glyph = Glyphs[i];
            paths[i] = TransformOutline(glyph.Shape.Outline, glyph.Transform);
            if (halo is not null)
            {
                canvas.StrokePath(paths[i], effect.HaloColor, halo);
            }
        }

        for (int i = 0; i < paths.Length; i++)
        {
            canvas.FillPath(paths[i], Paint, Glyphs[i].Shape.Rule);
        }

        return canvas.End();
    }
}
