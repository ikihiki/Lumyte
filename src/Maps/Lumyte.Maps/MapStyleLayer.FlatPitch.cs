namespace Lumyte.Maps;

/// <summary>Strict pitch-policy metadata for a zero-pitch, rotation-free orthographic map; no perspective is simulated.</summary>
public sealed partial class MapStyleLayer
{
    private MapStyleExpression?[]? _flatPitch;

    /// <summary>Clones a compatible circle or symbol pass with a camera-only pitch policy.</summary>
    /// <param name="property">Circle or symbol pitch policy.</param>
    /// <param name="expression">String-valued camera expression; feature dependence rejects.</param>
    /// <returns>Immutable pass; current camera modes have identical zero-pitch visual behavior.</returns>
    public MapStyleLayer WithFlatPitchPolicy(MapFlatPitchProperty property, MapStyleExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        if (!Enum.IsDefined(property) || expression.IsFeatureConstant == false ||
            (property is MapFlatPitchProperty.CircleAlignment or MapFlatPitchProperty.CircleScale ? PointRadius is null : Label is null))
        {
            throw new ArgumentException("Pitch policy must match the pass and be feature-independent.");
        }

        var clone = (MapStyleLayer)MemberwiseClone();
        clone._flatPitch = _flatPitch is null ? new MapStyleExpression?[4] : (MapStyleExpression?[])_flatPitch.Clone();
        clone._flatPitch[(int)property] = expression;
        return clone;
    }

    /// <summary>Validates and resolves requested policy; auto remains declarative because both planes coincide.</summary>
    /// <param name="property">Policy identity.</param>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>Strict mode string, not a claim of perspective camera support.</returns>
    public string ResolveFlatPitchPolicy(MapFlatPitchProperty property, double zoom)
    {
        if (!Enum.IsDefined(property) || !double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(property));
        }

        if (_flatPitch?[(int)property] is not { } expression)
        {
            return property switch
            {
                MapFlatPitchProperty.CircleAlignment => "viewport",
                MapFlatPitchProperty.CircleScale => "map",
                _ => "auto",
            };
        }

        object? value = expression.Evaluate(_translationFeature, zoom);
        return value is "map" or "viewport" ? (string)value
            : value is "auto" && property is MapFlatPitchProperty.IconAlignment or MapFlatPitchProperty.TextAlignment ? "auto"
            : throw new InvalidOperationException("Pitch policy must produce a supported plane or scale mode.");
    }

    internal void ValidateFlatPitchPolicies(double zoom)
    {
        if (_flatPitch is null)
        {
            return;
        }

        for (int index = 0; index < _flatPitch.Length; index++)
        {
            if (_flatPitch[index] is not null)
            {
                _ = ResolveFlatPitchPolicy((MapFlatPitchProperty)index, zoom);
            }
        }
    }
}
