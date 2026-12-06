using System.Collections.ObjectModel;
using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps;

/// <summary>Prepared raster pattern backgrounds without acquisition or upload during recording.</summary>
public sealed partial class MapStyleLayer
{
    /// <summary>Gets a value indicating whether this background uses a prepared image instead of a color.</summary>
    public bool HasBackgroundPattern => BackgroundSprites is not null;

    private IReadOnlyDictionary<string, MapPreparedSprite>? BackgroundSprites { get; init; }

    private MapStyleExpression? BackgroundPatternExpression { get; init; }

    /// <summary>Creates a world-aligned repeated background from a copied, borrowed raster catalog.</summary>
    /// <param name="sprites">At most 4096 prepared images, retained externally through every GPU completion.</param>
    /// <param name="selector">Feature-independent image name; missing names omit the pass.</param>
    /// <param name="rule">Optional zoom and visibility selection.</param>
    /// <param name="opacity">Optional feature-independent opacity.</param>
    /// <returns>An ordered background pass. Pattern crossfades and SDF images are unsupported.</returns>
    public static MapStyleLayer BackgroundPatternPass(
        IReadOnlyDictionary<string, MapPreparedSprite> sprites,
        MapStyleExpression selector,
        MapStyleRule? rule = null,
        MapStyleExpression? opacity = null)
    {
        ArgumentNullException.ThrowIfNull(sprites);
        ArgumentNullException.ThrowIfNull(selector);
        if (!selector.IsFeatureConstant)
        {
            throw new ArgumentException("Background patterns cannot depend on features.", nameof(selector));
        }

        IReadOnlyDictionary<string, MapPreparedSprite> copy = CopySprites(sprites);
        MapStyleLayer background = BackgroundPass(new(1, 1, 1, 1), rule, opacityExpression: opacity);
        return new("$background", background.Color, rule: rule)
        {
            IsBackground = true,
            BackgroundOpacityExpression = opacity,
            BackgroundSprites = copy,
            BackgroundPatternExpression = selector,
        };
    }

    /// <summary>Resolves a repeated image paint, including finite zoom/opacity validation before command writes.</summary>
    /// <param name="camera">Rotation-free Mercator camera.</param>
    /// <param name="viewport">Finite nonnegative logical-pixel viewport.</param>
    /// <returns>World-aligned paint, or null for an inactive pass or absent image.</returns>
    public PaintGraph2D? ResolveBackgroundPattern(MapCamera camera, Vector2 viewport)
    {
        if (!double.IsFinite(camera.Longitude) || !double.IsFinite(camera.Latitude) ||
            !double.IsFinite(camera.Zoom) || camera.Zoom is < 0 or > 22 ||
            !float.IsFinite(viewport.X) || !float.IsFinite(viewport.Y) || viewport.X < 0 || viewport.Y < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(camera));
        }

        if (!HasBackgroundPattern || ResolveBackgroundColor(camera.Zoom) is not { } color)
        {
            return null;
        }

        if (BackgroundPatternExpression!.Evaluate(_translationFeature, Math.Floor(camera.Zoom)) is not string name)
        {
            throw new InvalidOperationException("Background pattern must produce an image name.");
        }

        if (!BackgroundSprites!.TryGetValue(name, out MapPreparedSprite? sprite))
        {
            return null;
        }

        return RepeatedPattern(sprite, camera, viewport, color.A, Vector2.Zero);
    }

    private static IReadOnlyDictionary<string, MapPreparedSprite> CopySprites(IReadOnlyDictionary<string, MapPreparedSprite> sprites)
    {
        if (sprites.Count > 4096)
        {
            throw new ArgumentException("Background sprite catalog exceeds capacity.", nameof(sprites));
        }

        var copy = new Dictionary<string, MapPreparedSprite>(StringComparer.Ordinal);
        foreach ((string name, MapPreparedSprite sprite) in sprites)
        {
            ArgumentNullException.ThrowIfNull(sprite);
            if (name.Length is 0 or > 513 || !sprite.OpacitySamplingSupported)
            {
                throw new ArgumentException("Pattern names or sampler settings are unsupported.", nameof(sprites));
            }

            copy.Add(name, sprite);
        }

        if (copy.Count > 0 && copy.Values.All(sprite => sprite.SdfEncoding is not null))
        {
            throw new ArgumentException("Patterns require at least one prepared color sprite.", nameof(sprites));
        }

        return new ReadOnlyDictionary<string, MapPreparedSprite>(copy);
    }

    private static PaintGraph2D RepeatedPattern(MapPreparedSprite sprite, MapCamera camera, Vector2 viewport, float opacity, Vector2 translation)
    {
        if (sprite.SdfEncoding is not null)
        {
            throw new NotSupportedException("A distance field cannot be selected as a repeated color pattern.");
        }

        double scale = Math.Pow(2, camera.Zoom - Math.Floor(camera.Zoom));
        double world = 512 * Math.Pow(2, camera.Zoom);
        (double x, double y) = camera.Project();
        double width = sprite.Entry.LogicalWidth * scale;
        double height = sprite.Entry.LogicalHeight * scale;

        // Reduce world phase in double precision before constructing a float matrix.
        float left = (float)((((((viewport.X / 2.0) - (x * world)) + translation.X) % width) + width) % width);
        float top = (float)((((((viewport.Y / 2.0) - (y * world)) + translation.Y) % height) + height) % height);
        var pattern = PaintGraph2D.ImagePattern(new()
        {
            View = sprite.Image.View,
            Source = sprite.Entry.Region,
            Alpha = sprite.Image.Alpha,
            PatternToLocal = Matrix3x2.CreateScale((float)scale / sprite.Entry.PixelRatio) * Matrix3x2.CreateTranslation(left, top),
            TileX = ImageTileMode2D.Repeat,
            TileY = ImageTileMode2D.Repeat,
            Filter = sprite.Image.Sampler.Desc.MagFilter == FilterMode.Nearest ? ImageFilter2D.Nearest : ImageFilter2D.Linear,
        });
        return opacity == 1 ? pattern : PaintGraph2D.Opacity(opacity, pattern);
    }
}
