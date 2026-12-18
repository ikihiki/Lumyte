using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Styling;
using ControlWidget = Lumyte.UI.Controls.Compose.Definitions.Switch;

namespace Lumyte.UI.Controls;

/// <summary>Owns an independent accepted Switch value.</summary>
public class SwitchElement : SelectionControlElement<ControlWidget>
{
    private readonly UiComponentStyleState<SwitchStyle> _appearance = new();

    /// <summary>Initializes a new instance of the <see cref="SwitchElement"/> class.</summary>
    /// <param name="widget">The initial passive declaration.</param>
    protected internal SwitchElement(ControlWidget widget)
        : base(widget)
    {
        IsOn = widget.IsOn;
    }

    /// <summary>Gets a value indicating whether the accepted instance is checked.</summary>
    public bool IsOn { get; private set; }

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
    protected override bool? CheckedValue => IsOn;

    private SwitchStyle LayoutAppearance => UiComponentStyleState<SwitchStyle>.Resolve(
        ReadContext(UiThemeContext.Theme, StandardThemes.Light),
        ReadContext(UiStyleContext.Style, UiStyle.Empty, static (parent, local) => parent.Overlay(local)),
        Widget.Style);

    /// <inheritdoc/>
    protected override Action? PrepareUpdate(ControlWidget next, UiElementUpdateContext context)
    {
        Action? appearance = _appearance.Prepare(context, next.Style, InvalidateAppearance);
        if (ReferenceEquals(next, Widget) || (appearance is not null && next.IsOn == Widget.IsOn))
        {
            return appearance;
        }

        return () =>
        {
            appearance?.Invoke();
            IsOn = next.IsOn;
            InvalidateDrawing();
        };
    }

    /// <inheritdoc/>
    protected override void Activate() => Commit(!IsOn);

    /// <inheritdoc/>
    protected override void CommitChecked(bool value) => Commit(value);

    /// <inheritdoc/>
    protected override void OnRecord(DrawingCanvas2D canvas)
    {
        float size = Math.Min(MarkSize, Math.Min(ContentSize.X, ContentSize.Y));
        if (size <= 0)
        {
            return;
        }

        canvas.FillRoundedRect(new(0, size * 0.25f, size, size * 0.5f), CornerRadius, Background);
        canvas.FillRoundedRect(new(IsOn ? size * 0.5f : 0, size * 0.15f, size * 0.5f, size * 0.7f), CornerRadius, Foreground);
    }

    private void Commit(bool value)
    {
        if (IsOn == value)
        {
            return;
        }

        IsOn = value;
        InvalidateDrawing();
        Action<bool>? callback = Widget.OnChanged;
        callback?.Invoke(value);
    }

    private void InvalidateAppearance()
    {
        InvalidateLayout();
        InvalidateDrawing();
    }
}
