namespace Lumyte.Maps;

/// <summary>Camera-resolved orientation sharing immutable shaped geometry.</summary>
public sealed partial class MapLabelStyle
{
    /// <summary>Gets the literal rotation alignment.</summary>
    public MapSymbolRotationAlignment RotationAlignment { get; private set; }

    /// <summary>Gets the optional strict camera-only alignment expression.</summary>
    public MapStyleExpression? RotationAlignmentExpression { get; private set; }

    /// <summary>Copies point/along-line style with a literal alignment, clearing its expression.</summary>
    /// <param name="alignment">Defined auto/map/viewport/viewport-glyph policy.</param>
    /// <returns>An immutable resource-sharing style.</returns>
    public MapLabelStyle WithRotationAlignment(MapSymbolRotationAlignment alignment)
    {
        if (Placement is not MapLabelPlacement.Point and not MapLabelPlacement.AlongLine || !Enum.IsDefined(alignment))
        {
            throw new ArgumentException("Rotation alignment requires point/along-line placement and a defined enum.", nameof(alignment));
        }

        var clone = (MapLabelStyle)MemberwiseClone();
        clone.RotationAlignment = alignment;
        clone.RotationAlignmentExpression = null;
        return clone;
    }

    /// <summary>Copies point/along-line style with a strict camera-only alignment selector.</summary>
    /// <param name="alignment">Feature-independent auto/map/viewport/viewport-glyph expression.</param>
    /// <returns>An immutable snapshot validated before recording.</returns>
    public MapLabelStyle WithRotationAlignment(MapStyleExpression alignment)
    {
        ArgumentNullException.ThrowIfNull(alignment);
        if (Placement is not MapLabelPlacement.Point and not MapLabelPlacement.AlongLine || !alignment.IsFeatureConstant)
        {
            throw new NotSupportedException("Rotation alignment requires point/along-line placement and camera-only dependencies.");
        }

        var clone = (MapLabelStyle)MemberwiseClone();
        clone.RotationAlignmentExpression = alignment;
        return clone;
    }

    /// <summary>Resolves Auto to the concrete orientation for one finite camera state.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>Map, Viewport or ViewportGlyph, never Auto.</returns>
    public MapSymbolRotationAlignment ResolveRotationAlignment(double zoom)
    {
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        MapSymbolRotationAlignment alignment = RotationAlignmentExpression is null ? RotationAlignment : RotationAlignmentExpression.Evaluate(_translationFeature, zoom) switch
        {
            "auto" => MapSymbolRotationAlignment.Auto,
            "map" => MapSymbolRotationAlignment.Map,
            "viewport" => MapSymbolRotationAlignment.Viewport,
            "viewport-glyph" => MapSymbolRotationAlignment.ViewportGlyph,
            _ => throw new InvalidOperationException("Rotation alignment must produce auto/map/viewport/viewport-glyph."),
        };
        if (_iconOrientation && alignment == MapSymbolRotationAlignment.ViewportGlyph)
        {
            throw new InvalidOperationException("Icon alignment cannot use viewport-glyph.");
        }

        return alignment == MapSymbolRotationAlignment.Auto
            ? Placement == MapLabelPlacement.AlongLine ? MapSymbolRotationAlignment.Map : MapSymbolRotationAlignment.Viewport : alignment;
    }
}
