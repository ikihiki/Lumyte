using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;

namespace Lumyte.UI.Media;

/// <summary>Immutable theme-aware BusyIndicator appearance; null properties inherit.</summary>
public sealed record BusyIndicatorStyle : IUiComponentStyle<BusyIndicatorStyle>
{
    /// <summary>Gets the shared appearance identity.</summary>
    public static ThemeKey<BusyIndicatorStyle> ThemeKey { get; } = new(static (parent, local) => parent.Overlay(local));

    /// <summary>Gets the optional Color override.</summary>
    public SRgba<float>? Color { get; init => field = UiStyleValues.Color(value, nameof(Color)); }

    /// <inheritdoc/>
    public static BusyIndicatorStyle CreateDefault(UiTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return new()
        {
            Color = theme.Colors.Primary,
        };
    }

    /// <inheritdoc/>
    public BusyIndicatorStyle Overlay(BusyIndicatorStyle? local) => local is null ? this : this with
    {
        Color = local.Color ?? Color,
    };

    /// <inheritdoc/>
    public void Validate() => _ = UiStyleValues.Color(Color, nameof(Color));
}
