using Lumyte.Mathematics.Colors;

namespace Lumyte.UI.Styling;

/// <summary>Immutable semantic surface and content color tokens.</summary>
/// <param name="Surface">The base surface.</param>
/// <param name="OnSurface">Content on the base surface.</param>
/// <param name="Primary">The primary action surface.</param>
/// <param name="OnPrimary">Content on the primary surface.</param>
/// <param name="Outline">The standard outline.</param>
/// <param name="DisabledSurface">The inactive surface.</param>
/// <param name="OnDisabledSurface">Content on the inactive surface.</param>
public sealed record ThemeColors(
    SRgba<float> Surface,
    SRgba<float> OnSurface,
    SRgba<float> Primary,
    SRgba<float> OnPrimary,
    SRgba<float> Outline,
    SRgba<float> DisabledSurface,
    SRgba<float> OnDisabledSurface)
{
    internal void Validate()
    {
        ValidateColor(Surface);
        ValidateColor(OnSurface);
        ValidateColor(Primary);
        ValidateColor(OnPrimary);
        ValidateColor(Outline);
        ValidateColor(DisabledSurface);
        ValidateColor(OnDisabledSurface);
    }

    private static void ValidateColor(SRgba<float> color)
    {
        if (!float.IsFinite(color.R) || !float.IsFinite(color.G) || !float.IsFinite(color.B) || !float.IsFinite(color.A)
            || color.R < 0 || color.R > 1 || color.G < 0 || color.G > 1 || color.B < 0 || color.B > 1 || color.A < 0 || color.A > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(color));
        }
    }
}
