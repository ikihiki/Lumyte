using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Graphics.Text;

/// <summary>An immutable font-independent glyph outline shared across layouts.</summary>
public sealed class GlyphShape2D
{
    /// <summary>Initializes a new instance of the <see cref="GlyphShape2D"/> class.</summary>
    /// <param name="outline">Local glyph outline.</param>
    /// <param name="rule">Outline fill rule.</param>
    public GlyphShape2D(Path2D outline, FillRule2D rule = FillRule2D.NonZero)
    {
        ArgumentNullException.ThrowIfNull(outline);
        TextModelValidation2D.EnumValue(rule, nameof(rule));
        Outline = outline;
        Rule = rule;
        bool open = false;
        bool closed = true;
        foreach (PathSegment2D segment in outline.Segments)
        {
            if (segment.Verb == PathVerb2D.Move)
            {
                closed &= !open;
                open = true;
            }
            else if (segment.Verb == PathVerb2D.Close)
            {
                open = false;
            }
            else if (!open)
            {
                closed = false;
            }
        }

        ClosedContours = closed && !open;
    }

    /// <summary>Gets the local outline, independent of placement and fonts.</summary>
    public Path2D Outline { get; }

    /// <summary>Gets the outline fill rule.</summary>
    public FillRule2D Rule { get; }

    internal bool ClosedContours { get; }
}
