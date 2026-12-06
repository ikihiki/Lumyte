using System.Numerics;

namespace Lumyte.Maps;

/// <summary>Bounded affine fit for point icons around independently transformed prepared text.</summary>
public sealed partial class MapStyleLayer
{
    /// <summary>Gets the literal affine fitting mode.</summary>
    public MapIconTextFit IconTextFit { get; private set; }

    /// <summary>Gets logical-pixel padding in top/right/bottom/left order.</summary>
    public Vector4 IconTextFitPadding { get; private set; }

    /// <summary>Gets the optional camera-only fit-mode expression.</summary>
    public MapStyleExpression? IconTextFitExpression { get; private set; }

    /// <summary>Gets the optional camera-only four-value padding expression.</summary>
    public MapStyleExpression? IconTextFitPaddingExpression { get; private set; }

    /// <summary>Clones a paired point pass with literal fit and copied value padding.</summary>
    /// <param name="mode">Affine fit mode; explicit color-sprite stretch intervals preserve borders; no field encoding profile is inferred.</param>
    /// <param name="padding">Finite nonnegative top/right/bottom/left logical padding, each at most512.</param>
    /// <returns>A clone retaining immutable prepared resources and existing optional-member semantics.</returns>
    public MapStyleLayer WithIconTextFit(MapIconTextFit mode, Vector4 padding = default)
    {
        if (!Enum.IsDefined(mode) || !float.IsFinite(padding.X) || !float.IsFinite(padding.Y) ||
            !float.IsFinite(padding.Z) || !float.IsFinite(padding.W) ||
            padding.X < 0 || padding.Y < 0 || padding.Z < 0 || padding.W < 0 ||
            padding.X > 512 || padding.Y > 512 || padding.Z > 512 || padding.W > 512)
        {
            throw new ArgumentOutOfRangeException(nameof(padding));
        }

        if (mode != MapIconTextFit.None &&
            (Label is null || CompanionLabel is null || !Label.SupportsIconFit || !CompanionLabel.SupportsFitText))
        {
            throw new NotSupportedException("Icon fitting requires point pairs without icon halos; rotated stretch-sliced icons are unsupported.");
        }

        var clone = (MapStyleLayer)MemberwiseClone();
        clone.IconTextFitExpression = null;
        clone.IconTextFitPaddingExpression = null;
        clone.IconTextFit = mode;
        clone.IconTextFitPadding = padding;
        return clone;
    }

    /// <summary>Clones a compatible paired point pass with camera-only fit selection and padding.</summary>
    /// <param name="mode">Optional noninterpolated mode expression; null retains the literal mode.</param>
    /// <param name="padding">Optional four-number expression; null retains literal padding.</param>
    /// <returns>An immutable style sharing its prepared resources.</returns>
    public MapStyleLayer WithIconTextFitExpressions(MapStyleExpression? mode = null, MapStyleExpression? padding = null)
    {
        if (mode is { IsFeatureConstant: false } || padding is { IsFeatureConstant: false })
        {
            throw new NotSupportedException("Icon fitting mode and padding must be camera-only expressions.");
        }

        // Validate the possible active path even when the current literal mode is none.
        _ = WithIconTextFit(MapIconTextFit.Both, IconTextFitPadding);
        var clone = (MapStyleLayer)MemberwiseClone();
        clone.IconTextFitExpression = mode;
        clone.IconTextFitPaddingExpression = padding;
        return clone;
    }

    internal (MapIconTextFit Mode, Vector4 Padding) ResolveIconTextFit(double zoom)
    {
        MapIconTextFit mode = IconTextFit;
        if (IconTextFitExpression is not null)
        {
            mode = IconTextFitExpression.Evaluate(_translationFeature, zoom) switch
            {
                "none" => MapIconTextFit.None,
                "width" => MapIconTextFit.Width,
                "height" => MapIconTextFit.Height,
                "both" => MapIconTextFit.Both,
                _ => throw new InvalidOperationException("Icon text fit must produce none/width/height/both."),
            };
        }

        Vector4 padding = IconTextFitPadding;
        if (IconTextFitPaddingExpression is not null)
        {
            if (IconTextFitPaddingExpression.Evaluate(_translationFeature, zoom) is not IReadOnlyList<object?> values || values.Count != 4 ||
                !MapStyleNumber.TryGet(values[0], out double top) || !MapStyleNumber.TryGet(values[1], out double right) || !MapStyleNumber.TryGet(values[2], out double bottom) || !MapStyleNumber.TryGet(values[3], out double left) ||
                !double.IsFinite(top) || !double.IsFinite(right) || !double.IsFinite(bottom) || !double.IsFinite(left) ||
                top < 0 || right < 0 || bottom < 0 || left < 0 || top > 512 || right > 512 || bottom > 512 || left > 512)
            {
                throw new InvalidOperationException("Icon fit padding must produce four finite numbers in[0,512].");
            }

            padding = new((float)top, (float)right, (float)bottom, (float)left);
        }

        return (mode, padding);
    }
}
