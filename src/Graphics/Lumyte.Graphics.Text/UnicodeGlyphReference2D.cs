namespace Lumyte.Graphics.Text;

/// <summary>Associates a shaped glyph with a font snapshot and a single Unicode scalar.</summary>
/// <param name="Source">The independently owned font/variation source.</param>
/// <param name="Scalar">The Unicode scalar, never a glyph index.</param>
public readonly record struct UnicodeGlyphReference2D(UnicodeGlyphSource2D Source, int Scalar);
