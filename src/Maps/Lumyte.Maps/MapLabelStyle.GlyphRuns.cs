using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Borrowed glyph field bindings with separate run-space geometry and local sampling coordinates.</summary>
public sealed partial class MapLabelStyle
{
    private Dictionary<TextGeometry2D, MapPreparedGlyphRun.Binding>? _glyphBindings;

    internal MapLabelStyle BindGlyphRuns(IReadOnlyDictionary<string, MapPreparedGlyphRun> runs)
    {
        if (_icons is null)
        {
            throw new NotSupportedException("Glyph bindings require a prepared text selector catalog.");
        }

        var sprites = new Dictionary<TextGeometry2D, MapPreparedSprite>(ReferenceEqualityComparer.Instance);
        var bindings = new Dictionary<TextGeometry2D, MapPreparedGlyphRun.Binding>(ReferenceEqualityComparer.Instance);
        double paddingMargin = 0;
        foreach ((string text, MapPreparedGlyphRun run) in runs)
        {
            if (!_icons.TryGetValue(text, out (TextLayout2D Layout, long Charge) entry) || !ReferenceEquals(entry.Layout, run.Layout))
            {
                throw new ArgumentException("Glyph bindings must preserve the prepared layout identity.");
            }

            paddingMargin = Math.Max(paddingMargin, Math.Max(Math.Max(Math.Abs((double)run.PaddedBounds.X - run.Bounds.X), Math.Abs((double)run.PaddedBounds.Y - run.Bounds.Y)), Math.Max(Math.Abs((double)run.PaddedBounds.X + run.PaddedBounds.Width - run.Bounds.X - run.Bounds.Width), Math.Abs((double)run.PaddedBounds.Y + run.PaddedBounds.Height - run.Bounds.Y - run.Bounds.Height))));
            foreach (MapPreparedGlyphRun.Binding binding in run.Bindings)
            {
                if (bindings.Count == 65536)
                {
                    throw new ArgumentException("Glyph binding capacity exceeded.");
                }

                bindings.Add(binding.Geometry, binding);
                sprites.Add(binding.Geometry, binding.Sprite);
            }
        }

        var clone = (MapLabelStyle)MemberwiseClone();
        clone._glyphBindings = bindings;
        clone._rasterSprites = sprites;
        clone._visibilityMargin += 2 * paddingMargin * (PointScaleExpression is null ? PointScale : 1);
        return clone;
    }

    internal bool TryGetGlyphCoordinates(TextGeometry2D geometry, out Vector2 origin, out Path2D? localPath)
    {
        if (_glyphBindings is not null && _glyphBindings.TryGetValue(geometry, out MapPreparedGlyphRun.Binding? binding))
        {
            origin = binding.Origin;
            localPath = binding.LocalPath;
            return true;
        }

        origin = default;
        localPath = null;
        return false;
    }
}
