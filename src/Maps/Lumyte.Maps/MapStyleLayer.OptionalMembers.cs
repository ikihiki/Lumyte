namespace Lumyte.Maps;

/// <summary>Camera-only optional-member policies retaining pair-first placement and finite retries.</summary>
public sealed partial class MapStyleLayer
{
    /// <summary>Gets the optional camera expression permitting text without its icon.</summary>
    public MapStyleExpression? IconOptionalExpression { get; private set; }

    /// <summary>Gets the optional camera expression permitting an icon without its text.</summary>
    public MapStyleExpression? TextOptionalExpression { get; private set; }

    /// <summary>Copies literal optional-member flags and clears both camera expressions.</summary>
    /// <param name="iconOptional">Permit a text-only fallback.</param>
    /// <param name="textOptional">Permit an icon-only fallback.</param>
    /// <returns>An immutable paired pass with unchanged resources and fit settings.</returns>
    public MapStyleLayer WithOptionalMembers(bool iconOptional, bool textOptional)
    {
        ValidateOptionalPair();
        var clone = (MapStyleLayer)MemberwiseClone();
        clone.IconOptional = iconOptional;
        clone.TextOptional = textOptional;
        clone.IconOptionalExpression = null;
        clone.TextOptionalExpression = null;
        return clone;
    }

    /// <summary>Copies optional camera flags; null selects the corresponding existing literal value.</summary>
    /// <param name="iconOptional">Strict camera boolean permitting text-only fallback.</param>
    /// <param name="textOptional">Strict camera boolean permitting icon-only fallback.</param>
    /// <returns>A paired pass snapshot without acquiring resources or changing candidate capacity.</returns>
    public MapStyleLayer WithOptionalMembers(MapStyleExpression? iconOptional = null, MapStyleExpression? textOptional = null)
    {
        ValidateOptionalPair();
        if (iconOptional is { IsFeatureConstant: false } || textOptional is { IsFeatureConstant: false })
        {
            throw new NotSupportedException("Optional-member expressions must be camera-only.");
        }

        var clone = (MapStyleLayer)MemberwiseClone();
        clone.IconOptionalExpression = iconOptional;
        clone.TextOptionalExpression = textOptional;
        return clone;
    }

    /// <summary>Resolves whether missing or blocked icons permit text-only fallback.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>A strict boolean optional-member flag.</returns>
    public bool ResolveIconOptional(double zoom) => ResolveOptionalMember(IconOptionalExpression, IconOptional, zoom);

    /// <summary>Resolves whether missing or blocked text permits icon-only fallback.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>A strict boolean optional-member flag.</returns>
    public bool ResolveTextOptional(double zoom) => ResolveOptionalMember(TextOptionalExpression, TextOptional, zoom);

    private static bool ResolveOptionalMember(MapStyleExpression? expression, bool fallback, double zoom)
    {
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        return expression is null ? fallback : expression.Evaluate(_translationFeature, zoom) is bool value ? value
            : throw new InvalidOperationException("Optional-member flags must produce booleans.");
    }

    private void ValidateOptionalPair()
    {
        if (Label is null || CompanionLabel is null)
        {
            throw new NotSupportedException("Optional-member expressions require paired icon/text placement.");
        }
    }
}
