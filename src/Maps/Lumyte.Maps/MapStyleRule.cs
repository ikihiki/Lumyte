using System.Globalization;

namespace Lumyte.Maps;

/// <summary>Immutable typed attribute and continuous-zoom selection for one ordered paint pass.</summary>
public sealed partial class MapStyleRule
{
    private static readonly MapTileFeature _visibilityFeature = new(0, MapGeometryType.Point, [], []);

    /// <summary>Initializes a new instance of the <see cref="MapStyleRule"/> class.</summary>
    /// <param name="attributes">All required ordinal attribute/value pairs, without type coercion.</param>
    /// <param name="minZoom">Inclusive minimum zoom.</param>
    /// <param name="maxZoom">Exclusive maximum zoom; 23 includes zoom 22.</param>
    /// <param name="geometryType">Optional geometry restriction, including polygon outlines.</param>
    /// <param name="excludedAttributes">Any exact match rejects the feature; missing attributes are not matches.</param>
    /// <param name="sortKeyExpression">Optional finite numeric geometry sort key; stable ascending within each source tile.</param>
    /// <param name="visibilityExpression">Optional camera-only expression producing visible or none.</param>
    /// <param name="avoidSymbolEdges">Reject symbols whose padded ink crosses a source tile edge.</param>
    public MapStyleRule(IReadOnlyList<MapTileAttribute>? attributes = null, double minZoom = 0, double maxZoom = 23, MapGeometryType? geometryType = null, IReadOnlyList<MapTileAttribute>? excludedAttributes = null, MapStyleExpression? sortKeyExpression = null, MapStyleExpression? visibilityExpression = null, bool avoidSymbolEdges = false)
    {
        if (!double.IsFinite(minZoom) || !double.IsFinite(maxZoom) || minZoom < 0 || maxZoom > 23 || minZoom >= maxZoom)
        {
            throw new ArgumentOutOfRangeException(nameof(minZoom));
        }

        if (geometryType is { } type && !Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(geometryType));
        }

        if ((long)(attributes?.Count ?? 0) + (excludedAttributes?.Count ?? 0) > 64)
        {
            throw new ArgumentException("At most 64 attribute conditions are allowed.", nameof(attributes));
        }

        MapTileAttribute[] snapshot = attributes?.ToArray() ?? [];
        MapTileAttribute[] excluded = excludedAttributes?.ToArray() ?? [];
        foreach (MapTileAttribute attribute in snapshot.Concat(excluded))
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(attribute.Name);
            if (attribute.Value is not (string or float or double or long or ulong or bool))
            {
                throw new ArgumentException("Conditions must use MVT scalar types.", nameof(attributes));
            }
        }

        if (visibilityExpression is { IsFeatureConstant: false })
        {
            throw new ArgumentException("Layer visibility cannot depend on feature data.", nameof(visibilityExpression));
        }

        AvoidSymbolEdges = avoidSymbolEdges;
        VisibilityExpression = visibilityExpression;
        SortKeyExpression = sortKeyExpression;
        ExcludedAttributes = Array.AsReadOnly(excluded);
        Attributes = Array.AsReadOnly(snapshot);
        MinZoom = minZoom;
        MaxZoom = maxZoom;
        GeometryType = geometryType;
    }

    /// <summary>Gets the immutable all-of scalar conditions.</summary>
    public IReadOnlyList<MapTileAttribute> Attributes { get; }

    /// <summary>Gets the immutable any-match exclusions.</summary>
    public IReadOnlyList<MapTileAttribute> ExcludedAttributes { get; }

    /// <summary>Gets the inclusive minimum zoom.</summary>
    public double MinZoom { get; }

    /// <summary>Gets the exclusive maximum zoom.</summary>
    public double MaxZoom { get; }

    /// <summary>Gets the optional geometry restriction.</summary>
    public MapGeometryType? GeometryType { get; }

    /// <summary>Gets the optional tile-local ascending geometry sort key.</summary>
    public MapStyleExpression? SortKeyExpression { get; }

    /// <summary>Gets the camera-only visible/none expression.</summary>
    public MapStyleExpression? VisibilityExpression { get; }

    /// <summary>Gets a value indicating whether the literal policy requires symbols within source bounds; use ResolveAvoidSymbolEdges for camera state.</summary>
    public bool AvoidSymbolEdges { get; private set; }

    internal bool IncludePolygonOutlines { get; init; }

    internal Func<MapTileFeature, double, bool>? FeaturePredicate { get; init; }

    /// <summary>Resolves a finite numeric ordering key without type coercion.</summary>
    /// <param name="feature">Immutable source feature.</param>
    /// <param name="zoom">Current camera zoom.</param>
    /// <returns>A finite ordering key.</returns>
    public double ResolveSortKey(MapTileFeature feature, double zoom)
    {
        if (SortKeyExpression is null)
        {
            return 0;
        }

        object? result = SortKeyExpression.Evaluate(feature, zoom);
        if (result is not (double or float or long or ulong or int or decimal))
        {
            throw new InvalidOperationException("Geometry sort key must produce a finite number.");
        }

        double value = Convert.ToDouble(result, CultureInfo.InvariantCulture);
        return double.IsFinite(value) ? value : throw new InvalidOperationException("Geometry sort key must produce a finite number.");
    }

    /// <summary>Resolves zoom range and camera visibility before any feature or paint evaluation.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>Whether the layer is visible at this zoom.</returns>
    public bool IsVisible(double zoom)
    {
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        if (zoom < MinZoom || zoom >= MaxZoom)
        {
            return false;
        }

        return VisibilityExpression?.Evaluate(_visibilityFeature, zoom) switch
        {
            null when VisibilityExpression is null => true,
            "visible" => true,
            "none" => false,
            _ => throw new InvalidOperationException("Layer visibility must produce visible or none."),
        };
    }

    internal bool Matches(MapTileFeature feature, double zoom)
    {
        if (!IsVisible(zoom) || (GeometryType is not null && feature.GeometryType != GeometryType))
        {
            return false;
        }

        for (int index = 0; index < Attributes.Count; index++)
        {
            MapTileAttribute required = Attributes[index];
            bool found = false;
            foreach (MapTileAttribute actual in feature.Attributes)
            {
                if (actual.Name == required.Name && Equals(actual.Value, required.Value))
                {
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                return false;
            }
        }

        for (int index = 0; index < ExcludedAttributes.Count; index++)
        {
            MapTileAttribute excluded = ExcludedAttributes[index];
            foreach (MapTileAttribute actual in feature.Attributes)
            {
                if (actual.Name == excluded.Name && Equals(actual.Value, excluded.Value))
                {
                    return false;
                }
            }
        }

        return FeaturePredicate?.Invoke(feature, zoom) ?? true;
    }
}
