namespace Lumyte.Maps;

/// <summary>Immutable typed attribute and continuous-zoom selection for one ordered paint pass.</summary>
public sealed class MapStyleRule
{
    /// <summary>Initializes a new instance of the <see cref="MapStyleRule"/> class.</summary>
    /// <param name="attributes">All required ordinal attribute/value pairs, without type coercion.</param>
    /// <param name="minZoom">Inclusive minimum zoom.</param>
    /// <param name="maxZoom">Exclusive maximum zoom; 23 includes zoom 22.</param>
    /// <param name="geometryType">Optional geometry restriction, including polygon outlines.</param>
    /// <param name="excludedAttributes">Any exact match rejects the feature; missing attributes are not matches.</param>
    public MapStyleRule(IReadOnlyList<MapTileAttribute>? attributes = null, double minZoom = 0, double maxZoom = 23, MapGeometryType? geometryType = null, IReadOnlyList<MapTileAttribute>? excludedAttributes = null)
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

    internal bool IncludePolygonOutlines { get; init; }

    internal Func<MapTileFeature, double, bool>? FeaturePredicate { get; init; }

    internal bool Matches(MapTileFeature feature, double zoom)
    {
        if (zoom < MinZoom || zoom >= MaxZoom || (GeometryType is not null && feature.GeometryType != GeometryType))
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
