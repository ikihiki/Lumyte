using Lumyte.Mathematics.Colors;
using Lumyte.UI.Collections;
using Lumyte.UI.Controls;
using Lumyte.UI.Media;
using Lumyte.UI.Styling;
using Lumyte.UI.TextEditing;

namespace Lumyte.UI;

/// <summary>Coordinated component themes for the standard UI library.</summary>
public static class ModernThemes
{
    /// <summary>Gets the shared control radius token, overridable in a theme or local style.</summary>
    public static ThemeToken<float> Radius => StandardAppearance.Radius;

    /// <summary>Gets the horizontal editor inset token.</summary>
    public static ThemeToken<float> InputHorizontalPadding => StandardAppearance.InputHorizontalPadding;

    /// <summary>Gets the vertical editor inset token.</summary>
    public static ThemeToken<float> InputVerticalPadding => StandardAppearance.InputVerticalPadding;

    /// <summary>Gets the shared selection mark size token.</summary>
    public static ThemeToken<float> MarkSize => StandardAppearance.MarkSize;

    /// <summary>Gets the switch track width token.</summary>
    public static ThemeToken<float> SwitchSize => StandardAppearance.SwitchSize;

    /// <summary>Gets the shared label gap token.</summary>
    public static ThemeToken<float> Gap => StandardAppearance.Gap;

    /// <summary>Gets the raised neutral surface token.</summary>
    public static ThemeToken<SRgba<float>> Raised => StandardAppearance.Raised;

    /// <summary>Gets the neutral hover surface token.</summary>
    public static ThemeToken<SRgba<float>> Hover => StandardAppearance.Hover;

    /// <summary>Gets the accent hover token.</summary>
    public static ThemeToken<SRgba<float>> AccentHover => StandardAppearance.AccentHover;

    /// <summary>Gets the accent pressed token.</summary>
    public static ThemeToken<SRgba<float>> AccentPressed => StandardAppearance.AccentPressed;

    /// <summary>Gets the soft selection surface token.</summary>
    public static ThemeToken<SRgba<float>> Selection => StandardAppearance.Selection;

    /// <summary>Gets the light palette and component recipes.</summary>
    public static UiTheme Light { get; } = Create(false);

    /// <summary>Gets the dark palette and component recipes.</summary>
    public static UiTheme Dark { get; } = Create(true);

    private static UiTheme Create(bool dark)
    {
        UiTheme theme = StandardAppearance.Create(dark);
        var panel = new ControlSurfaceStyle
        {
            BackgroundToken = Raised,
            BorderColorToken = ThemeTokens.Colors.DisabledSurface,
            DisabledBackgroundToken = ThemeTokens.Colors.DisabledSurface,
            CornerRadiusToken = Radius,
            BorderWidth = 1,
        };
        var header = new ControlSurfaceStyle
        {
            BackgroundToken = ThemeTokens.Colors.Surface,
            HoverBackgroundToken = Hover,
            PressedBackgroundToken = Selection,
            SelectedBackgroundToken = Selection,
            DisabledBackgroundToken = ThemeTokens.Colors.DisabledSurface,
            CornerRadiusToken = Radius,
        };
        return theme
            .With(ControlSurfaceStyle.ExpanderKey, header)
            .With(ControlSurfaceStyle.TabItemKey, header)
            .With(ControlSurfaceStyle.TabViewKey, panel)
            .With(ControlSurfaceStyle.MenuKey, panel)
            .With(ControlSurfaceStyle.DialogContentKey, panel)
            .With(ControlSurfaceStyle.ToastKey, panel)
            .With(ButtonStyle.ThemeKey, new ButtonStyle
            {
                CornerRadiusToken = Radius,
                HoverBackgroundToken = AccentHover,
                PressedBackgroundToken = AccentPressed,
            })
            .With(CheckBoxStyle.ThemeKey, new CheckBoxStyle
            {
                CornerRadiusToken = Radius,
                MarkSizeToken = MarkSize,
                GapToken = Gap,
                TrackColorToken = ThemeTokens.Colors.DisabledSurface,
                HoverTrackColorToken = AccentHover,
                PressedTrackColorToken = AccentPressed,
            })
            .With(RadioButtonStyle.ThemeKey, new RadioButtonStyle
            {
                CornerRadius = 12,
                MarkSizeToken = MarkSize,
                GapToken = Gap,
                TrackColorToken = ThemeTokens.Colors.DisabledSurface,
                HoverTrackColorToken = AccentHover,
                PressedTrackColorToken = AccentPressed,
            })
            .With(SwitchStyle.ThemeKey, new SwitchStyle
            {
                CornerRadiusToken = Radius,
                MarkSizeToken = SwitchSize,
                GapToken = Gap,
                TrackColorToken = ThemeTokens.Colors.DisabledSurface,
                HoverTrackColorToken = AccentHover,
                PressedTrackColorToken = AccentPressed,
            })
            .With(ToggleButtonStyle.ThemeKey, new ToggleButtonStyle
            {
                CornerRadiusToken = Radius,
                MarkSizeToken = MarkSize,
                GapToken = Gap,
                TrackColorToken = ThemeTokens.Colors.DisabledSurface,
                HoverTrackColorToken = AccentHover,
                PressedTrackColorToken = AccentPressed,
            })
            .With(SliderStyle.ThemeKey, new SliderStyle
            {
                CornerRadiusToken = Radius,
                HoverThumbColorToken = AccentHover,
                PressedThumbColorToken = AccentPressed,
            })
            .With(RangeSliderStyle.ThemeKey, new RangeSliderStyle
            {
                CornerRadiusToken = Radius,
                HoverThumbColorToken = AccentHover,
                PressedThumbColorToken = AccentPressed,
            })
            .With(ScrollBarStyle.ThemeKey, new ScrollBarStyle
            {
                CornerRadiusToken = Radius,
                HoverThumbColorToken = AccentHover,
                PressedThumbColorToken = AccentPressed,
            })
            .With(ProgressBarStyle.ThemeKey, new ProgressBarStyle { CornerRadiusToken = Radius })
            .With(ComboBoxStyle.ThemeKey, new ComboBoxStyle
            {
                CornerRadiusToken = Radius,
                BackgroundToken = Raised,
                HoverBackgroundToken = Hover,
            })
            .With(CollectionItemStyle.ThemeKey, new CollectionItemStyle
            {
                BackgroundToken = ThemeTokens.Colors.Surface,
                HoverBackgroundToken = Hover,
                SelectedBackgroundToken = Selection,
            })
            .With(DataGridStyle.ThemeKey, new DataGridStyle
            {
                HeaderBackgroundToken = ThemeTokens.Colors.DisabledSurface,
                CellBackgroundToken = Raised,
                SelectedBackgroundToken = Selection,
            })
            .With(MenuItemStyle.ThemeKey, new MenuItemStyle
            {
                ForegroundToken = ThemeTokens.Colors.OnSurface,
                DisabledForegroundToken = ThemeTokens.Colors.OnDisabledSurface,
            })
            .With(BusyIndicatorStyle.ThemeKey, new BusyIndicatorStyle
            {
                ColorToken = ThemeTokens.Colors.Primary,
            })
            .With(ImeCandidateStyle.ThemeKey, new ImeCandidateStyle
            {
                BackgroundToken = Raised,
                ForegroundToken = ThemeTokens.Colors.OnSurface,
                SelectedBackgroundToken = Selection,
                SelectedForegroundToken = ThemeTokens.Colors.OnSurface,
                PaddingToken = Gap,
                RowSpacing = 4,
            })
            .With(TextBoxStyle.ThemeKey, new TextBoxStyle
            {
                ContentPaddingHorizontalToken = InputHorizontalPadding,
                ContentPaddingVerticalToken = InputVerticalPadding,
                CenterSingleLine = true,
                BackgroundToken = Raised,
                DisabledBackgroundToken = ThemeTokens.Colors.DisabledSurface,
                BorderColorToken = ThemeTokens.Colors.Outline,
                FocusBorderColorToken = ThemeTokens.Colors.Primary,
                CornerRadiusToken = Radius,
                BorderWidth = 1,
                SelectionBackgroundToken = Selection,
                CaretColorToken = ThemeTokens.Colors.Primary,
                CompositionUnderlineColorToken = ThemeTokens.Colors.Primary,
            });
    }

    private static SRgba<float> Color(int rgb) => new(
        ((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1);
}
