namespace Lumyte.Maps;

/// <summary>Prepared borrowed color-image selection for line-coordinate paint; no acquisition in Record.</summary>
public sealed partial class MapStyleLayer
{
    /// <summary>Gets a value indicating whether this line pass selects a prepared repeated color image.</summary>
    public bool HasLinePattern => LineSprites is not null;

    private IReadOnlyDictionary<string, MapPreparedSprite>? LineSprites { get; set; }

    private MapStyleExpression? LinePatternSelector { get; set; }

    private MapStyleExpression? LinePatternOpacity { get; set; }

    private MapStyleExpression? LinePatternFloorWidth { get; set; }

    /// <summary>Copies a bounded solid-line pass with a prepared image selector, independent of line-color.</summary>
    /// <param name="sprites">Bounded copied catalog of borrowed prepared sprites.</param>
    /// <param name="selector">String literal/feature/camera expression; camera evaluated at integer zoom.</param>
    /// <param name="opacity">Optional numeric policy at continuous camera zoom, default1.</param>
    /// <param name="floorWidth">Optional original width policy at integer zoom; null uses resolved stroke width.</param>
    /// <returns>Immutable line pass. Dash/gradient/offset/gap combinations are explicitly unsupported here.</returns>
    public MapStyleLayer WithLinePattern(IReadOnlyDictionary<string, MapPreparedSprite> sprites, MapStyleExpression selector, MapStyleExpression? opacity = null, MapStyleExpression? floorWidth = null)
    {
        ArgumentNullException.ThrowIfNull(sprites);
        ArgumentNullException.ThrowIfNull(selector);
        if (Stroke is null || Label is not null || PointRadius is not null || Dash is not null || LineGradient is not null
            || LineOffset != 0 || LineOffsetExpression is not null || LineGapWidth != 0 || LineGapWidthExpression is not null)
        {
            throw new NotSupportedException("Line patterns currently require lines without dash/gradient/offset/gap.");
        }

        var clone = (MapStyleLayer)MemberwiseClone();
        clone.LineSprites = CopySprites(sprites);
        clone.LinePatternSelector = selector;
        clone.LinePatternOpacity = opacity;
        clone.LinePatternFloorWidth = floorWidth;
        return clone;
    }

    internal (MapPreparedSprite? Sprite, float Opacity, float FloorWidth) ResolveLinePattern(MapTileFeature feature, double zoom)
    {
        if (LinePatternSelector!.Evaluate(feature, Math.Floor(zoom)) is not string name)
        {
            throw new InvalidOperationException("Line pattern selector must produce an image name.");
        }

        double opacity = LinePatternOpacity is null ? 1 : MapStyleNumber.Require(LinePatternOpacity.Evaluate(feature, zoom));
        double floor = LinePatternFloorWidth is null ? Stroke!.Width : MapStyleNumber.Require(LinePatternFloorWidth.Evaluate(feature, Math.Floor(zoom)));
        if (!double.IsFinite(opacity) || opacity is < 0 or > 1 || !double.IsFinite(floor) || floor <= 0 || floor > 65536)
        {
            throw new InvalidOperationException("Line pattern opacity or integer-zoom width is outside capacity.");
        }

        if (!LineSprites!.TryGetValue(name, out MapPreparedSprite? sprite))
        {
            return (null, (float)opacity, (float)floor);
        }

        int width = (int)sprite.Entry.Region.Width;
        if (sprite.SdfEncoding is not null || width is < 2 or > 512 || (width & (width - 1)) != 0)
        {
            throw new NotSupportedException("Selected line patterns require color sprites of power-of-two width2..512.");
        }

        if (floor / sprite.Entry.Region.Height < 1d / 512 || Stroke!.Width / sprite.Entry.Region.Height < 1d / 512)
        {
            throw new InvalidOperationException("Line pattern texel scale exceeds the supported coordinate precision.");
        }

        return (sprite, (float)opacity, (float)floor);
    }

    private MapStyleLayer CopyLinePattern(MapStyleLayer active)
    {
        var clone = (MapStyleLayer)active.MemberwiseClone();
        clone.LineSprites = LineSprites;
        clone.LinePatternSelector = LinePatternSelector;
        clone.LinePatternOpacity = LinePatternOpacity;
        clone.LinePatternFloorWidth = LinePatternFloorWidth;
        return clone;
    }
}
