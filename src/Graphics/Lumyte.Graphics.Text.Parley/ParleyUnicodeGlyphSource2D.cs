using System.Text;

namespace Lumyte.Graphics.Text.Parley;

// Immutable font bytes outlive the shaping engine. A block uses one temporary engine, never one atlas allocation per glyph.
internal sealed class ParleyUnicodeGlyphSource2D(byte[] fontData, ParleyTextOptions2D options) : UnicodeGlyphSource2D
{
    private readonly object _gate = new();
    private readonly Dictionary<(int First, int Count), IReadOnlyList<GlyphShape2D?>> _ranges = [];

    public override IReadOnlyList<GlyphShape2D?> LoadRange(int firstScalar, int count)
    {
        lock (_gate)
        {
            if (_ranges.TryGetValue((firstScalar, count), out IReadOnlyList<GlyphShape2D?>? previous))
            {
                return previous;
            }

            using var engine = new ParleyTextEngine2D();
            string registered = engine.AddFont(fontData);
            ParleyTextOptions2D isolated = options with
            {
                FontFamily = registered,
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

                ParleyTextLayout2D layout = engine.CreateDetailedLayout(new Rune(scalar).ToString(), isolated);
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
    }
}
