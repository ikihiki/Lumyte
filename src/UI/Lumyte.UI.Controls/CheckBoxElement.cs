using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;
using ControlWidget = Lumyte.UI.Controls.Compose.Definitions.CheckBox;

namespace Lumyte.UI.Controls;

/// <summary>Owns an independent accepted CheckBox value.</summary>
public class CheckBoxElement : SelectionControlElement<ControlWidget>
{
    private readonly UiComponentStyleState<CheckBoxStyle> _appearance = new();

    /// <summary>Initializes a new instance of the <see cref="CheckBoxElement"/> class.</summary>
    /// <param name="widget">The initial passive declaration.</param>
    protected internal CheckBoxElement(ControlWidget widget)
        : base(widget)
    {
        IsChecked = widget.IsChecked;
    }

    /// <summary>Gets a value indicating whether the accepted instance is checked.</summary>
    public bool? IsChecked { get; private set; }

    /// <inheritdoc/>
    protected override WidgetChildren ContentSlot => Widget.Children;

    /// <inheritdoc/>
    protected override WidgetChildren BackgroundSlot => Widget.BackgroundChildren;

    /// <inheritdoc/>
    protected override float MarkSize => LayoutAppearance.MarkSize!.Value;

    /// <inheritdoc/>
    protected override float Gap => LayoutAppearance.Gap!.Value;

    /// <inheritdoc/>
    protected override SRgba<float> Foreground => IsEffectivelyEnabled ? _appearance.Value.Foreground!.Value : _appearance.Value.DisabledForeground!.Value;

    /// <inheritdoc/>
    protected override SRgba<float> Background => UiStyleValues.StateColor((CheckedValue == true ? _appearance.Value.SelectedTrackColor : _appearance.Value.TrackColor)!.Value, _appearance.Value.DisabledTrackColor, _appearance.Value.PressedTrackColor, _appearance.Value.HoverTrackColor, IsEffectivelyEnabled, IsPressed, IsPointerOver);

    /// <inheritdoc/>
    protected override float CornerRadius => _appearance.Value.CornerRadius!.Value;

    /// <inheritdoc/>
    protected override bool? CheckedValue => IsChecked;

    private CheckBoxStyle LayoutAppearance => UiComponentStyleState<CheckBoxStyle>.Resolve(
        ReadContext(UiThemeContext.Theme, StandardThemes.Light),
        ReadContext(UiStyleContext.Style, UiStyle.Empty, static (parent, local) => parent.Overlay(local)),
        Widget.Style);

    /// <inheritdoc/>
    protected override Action? PrepareUpdate(ControlWidget next, UiElementUpdateContext context)
    {
        Action? appearance = _appearance.Prepare(context, next.Style, InvalidateAppearance);
        if (ReferenceEquals(next, Widget) || (appearance is not null && next.IsChecked == Widget.IsChecked))
        {
            return appearance;
        }

        return () =>
        {
            appearance?.Invoke();
            IsChecked = next.IsChecked;
            InvalidateDrawing();
        };
    }

    /// <inheritdoc/>
    protected override void Activate() => Commit(Widget.ThreeState ? IsChecked switch { false => true, true => null, null => false } : IsChecked != true);

    /// <inheritdoc/>
    protected override void CommitChecked(bool value) => Commit(value);

    private void Commit(bool? value)
    {
        if (IsChecked == value)
        {
            return;
        }

        IsChecked = value;
        InvalidateDrawing();
        Action<bool?>? callback = Widget.OnChanged;
        callback?.Invoke(value);
    }

    private void InvalidateAppearance()
    {
        InvalidateLayout();
        InvalidateDrawing();
    }
}
