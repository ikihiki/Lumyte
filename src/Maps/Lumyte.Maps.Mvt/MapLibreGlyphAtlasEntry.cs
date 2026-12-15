using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps.Mvt;

/// <summary>Copied source glyph metrics and optional bitmap rectangle, without retaining PBF bitmap/range objects.</summary>
/// <param name="Id">Unicode scalar identity.</param>
/// <param name="Name">Exact prepared sprite lookup name, scoped externally by the atlas owner.</param>
/// <param name="Region">Source texel rectangle including the three-texel protocol border, or null for a blank glyph.</param>
/// <param name="Width">Unpadded source ink width.</param>
/// <param name="Height">Unpadded source ink height.</param>
/// <param name="Left">Source-unit signed horizontal bearing.</param>
/// <param name="Top">Source-unit signed vertical bearing.</param>
/// <param name="Advance">Source-unit horizontal advance; no shaping or kerning is inferred.</param>
public sealed record MapLibreGlyphAtlasEntry(uint Id, string Name, Rect2D? Region, int Width, int Height, int Left, int Top, int Advance);
