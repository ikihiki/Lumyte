using System.Collections.Immutable;

namespace Lumyte.Maps.Mvt;

/// <summary>Copied CPU glyph bitmap and metrics; no distance encoding profile, shaping or GPU ownership is inferred.</summary>
/// <param name="Id">Unicode scalar identity.</param>
/// <param name="Width">Unpadded ink width.</param>
/// <param name="Height">Unpadded ink height.</param>
/// <param name="Left">Signed horizontal bearing.</param>
/// <param name="Top">Signed vertical bearing.</param>
/// <param name="Advance">Horizontal advance in source glyph units.</param>
/// <param name="Bitmap">Copied raw alpha bytes with the protocol's three-texel border, or empty for a blank glyph.</param>
public sealed record MapLibreGlyph(uint Id, int Width, int Height, int Left, int Top, int Advance, ImmutableArray<byte> Bitmap);
