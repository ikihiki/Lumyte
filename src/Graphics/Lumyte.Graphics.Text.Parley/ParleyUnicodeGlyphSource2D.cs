using System.Text;

namespace Lumyte.Graphics.Text.Parley;

// Immutable font bytes outlive the parent shaping engine. The bounded pool owns
// registered native contexts, while this source owns only completed CPU ranges.
internal sealed class ParleyUnicodeGlyphSource2D(byte[] fontData, ParleyTextOptions2D options, ParleyUnicodeContextPool2D? contexts = null) : UnicodeGlyphSource2D
{
    private readonly object _gate = new();
    private readonly Dictionary<(int First, int Count), IReadOnlyList<GlyphShape2D?>> _ranges = [];
    private readonly ParleyUnicodeContextPool2D _contexts = contexts ?? ParleyUnicodeContextPool2D.Shared;

    public override IReadOnlyList<GlyphShape2D?> LoadRange(int firstScalar, int count)
    {
        lock (_gate)
        {
            if (_ranges.TryGetValue((firstScalar, count), out IReadOnlyList<GlyphShape2D?>? previous))
            {
                return previous;
            }

            using ParleyUnicodeContextPool2D.Lease context = _contexts.Rent(fontData);
            if (count > 256)
            {
                // Public sources may receive larger requests than Text's bounded blocks.
                // Keep that behavior, but do not retain their potentially large native caches.
                context.Discard();
            }

            try
            {
                ParleyTextOptions2D isolated = options with
                {
                    FontFamily = context.Family,
                    FallbackFontFamilies = [],
                    FontSize = 32,
                    WrappingLength = float.PositiveInfinity,
                    Decorations = ParleyTextDecorations2D.None,
                    IncludeEditingGeometry = false,
                    TextRuns = [],
                    NormalizeForMtsdf = false,
                };
                var shapes = new GlyphShape2D?[count];
                for (int index = 0; index < count; index++)
                {
                    int scalar = firstScalar + index;
                    if (!Rune.IsValid(scalar) || Rune.IsControl(new(scalar)))
                    {
                        continue;
                    }

                    ParleyTextLayout2D layout = context.Engine.CreateDetailedLayout(new Rune(scalar).ToString(), isolated);
                    if (layout.Glyphs.Count == 1 && layout.Glyphs[0].GlyphId != 0 && !layout.Glyphs[0].IsColor
                        && layout.Layout.Geometry.Count == 1 && layout.Layout.Geometry[0].Glyph is { } glyph)
                    {
                        shapes[index] = glyph.Shape;
                    }
                }

                IReadOnlyList<GlyphShape2D?> snapshot = Array.AsReadOnly(shapes);
                if (_ranges.Count >= 256)
                {
                    _ranges.Remove(_ranges.Keys.First());
                }

                _ranges[(firstScalar, count)] = snapshot;
                return snapshot;
            }
            catch
            {
                // A failed native/layout operation must not poison another source's lease.
                context.Discard();
                throw;
            }
        }
    }
}
