using System.Numerics;

namespace Lumyte.Graphics.Text;

/// <summary>A shared glyph's local-to-run placement.</summary>
/// <param name="Shape">The independently owned outline snapshot.</param>
/// <param name="Transform">The finite local-to-run transform.</param>
public readonly record struct GlyphPlacement2D(GlyphShape2D Shape, Matrix3x2 Transform)
{
    /// <summary>Gets the canonical single-scalar source, or null for path-only shaping results.</summary>
    public UnicodeGlyphReference2D? Unicode { get; init; }
}
