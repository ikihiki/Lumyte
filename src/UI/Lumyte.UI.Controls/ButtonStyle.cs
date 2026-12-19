using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Controls;

/// <summary>Immutable standard button appearance with explicit color overrides.</summary>
public sealed record ButtonStyle
{
    /// <summary>Gets the component theme identity.</summary>
    public static ThemeKey<ButtonStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local), static _ => new()
    {
        CornerRadiusToken = StandardAppearance.Radius,
        HoverBackgroundToken = StandardAppearance.AccentHover,
        PressedBackgroundToken = StandardAppearance.AccentPressed,
    });

    /// <summary>Gets the default appearance.</summary>
    public static ButtonStyle Default { get; } = new();

    /// <summary>Gets the optional token supplying Background when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? BackgroundToken { get; init; }

    /// <summary>Gets the optional token supplying PressedBackground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? PressedBackgroundToken { get; init; }

    /// <summary>Gets the optional token supplying HoverBackground when no fixed value is specified.</summary>
    public ThemeToken<SRgba<float>>? HoverBackgroundToken { get; init; }

    /// <summary>Gets the optional token supplying CornerRadius when no fixed value is specified.</summary>
    public ThemeToken<float>? CornerRadiusToken { get; init; }

    /// <summary>Gets an optional background overriding the primary token.</summary>
    public SRgba<float>? Background { get; init; }

    /// <summary>Gets an optional held background.</summary>
    public SRgba<float>? PressedBackground { get; init; }

    /// <summary>Gets an optional hover background.</summary>
    public SRgba<float>? HoverBackground { get; init; }

    /// <summary>Gets the corner radius in logical units.</summary>
    public float? CornerRadius { get; init; }

    /// <summary>Resolves token references after all property overlays.</summary>
    /// <param name="resolver">The current token environment.</param>
    /// <returns>A concrete immutable style.</returns>
    public ButtonStyle ResolveTokens(ThemeResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ButtonStyle value = this with
        {
            Background = Background ?? (BackgroundToken is { } tokenBackground ? resolver.Resolve(tokenBackground) : (SRgba<float>?)null),
            BackgroundToken = null,
            PressedBackground = PressedBackground ?? (PressedBackgroundToken is { } tokenPressedBackground ? resolver.Resolve(tokenPressedBackground) : (SRgba<float>?)null),
            PressedBackgroundToken = null,
            HoverBackground = HoverBackground ?? (HoverBackgroundToken is { } tokenHoverBackground ? resolver.Resolve(tokenHoverBackground) : (SRgba<float>?)null),
            HoverBackgroundToken = null,
            CornerRadius = CornerRadius ?? (CornerRadiusToken is { } tokenCornerRadius ? resolver.Resolve(tokenCornerRadius) : (float?)null),
            CornerRadiusToken = null,
        };
        value.Validate();
        return value;
    }

    internal ButtonStyle Overlay(ButtonStyle? patch) => patch is null ? this : this with
    {
        Background = patch.Background ?? (patch.BackgroundToken is null ? Background : null),
        BackgroundToken = patch.Background is not null ? null : patch.BackgroundToken ?? BackgroundToken,
        PressedBackground = patch.PressedBackground ?? (patch.PressedBackgroundToken is null ? PressedBackground : null),
        PressedBackgroundToken = patch.PressedBackground is not null ? null : patch.PressedBackgroundToken ?? PressedBackgroundToken,
        HoverBackground = patch.HoverBackground ?? (patch.HoverBackgroundToken is null ? HoverBackground : null),
        HoverBackgroundToken = patch.HoverBackground is not null ? null : patch.HoverBackgroundToken ?? HoverBackgroundToken,
        CornerRadius = patch.CornerRadius ?? (patch.CornerRadiusToken is null ? CornerRadius : null),
        CornerRadiusToken = patch.CornerRadius is not null ? null : patch.CornerRadiusToken ?? CornerRadiusToken,
    };

    internal void Validate()
    {
        if (CornerRadius is { } radius && (!float.IsFinite(radius) || radius < 0))
        {
            throw new ArgumentOutOfRangeException(nameof(CornerRadius));
        }

        if (Background is { } background)
        {
            ControlStyle.Validate(background);
        }

        if (HoverBackground is { } hover)
        {
            ControlStyle.Validate(hover);
        }

        if (PressedBackground is { } pressed)
        {
            ControlStyle.Validate(pressed);
        }
    }
}
