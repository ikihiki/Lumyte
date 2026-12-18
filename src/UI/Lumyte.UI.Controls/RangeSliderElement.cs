using Lumyte.Mathematics.Colors;
using Lumyte.UI.ControlPrimitives;
using Lumyte.UI.Styling;
using ControlWidget = Lumyte.UI.Controls.Compose.Definitions.RangeSlider;

namespace Lumyte.UI.Controls;

/// <summary>Owns accepted RangeSlider state independently of its declaration.</summary>
/// <param name="widget">The passive configuration.</param>
public sealed class RangeSliderElement(ControlWidget widget) : SliderElementBase<ControlWidget>(widget)
{
    private readonly UiComponentStyleState<RangeSliderStyle> _appearance = new();

    private bool _upper;

    /// <summary>Gets the accepted value.</summary>
    public SliderRange Value { get; private set; } = Adopt(widget);

    /// <summary>Gets a value indicating whether the upper thumb is selected.</summary>
    public bool IsUpperThumbSelected => _upper;

    /// <inheritdoc/>
    protected override bool HasTrackVisual => Widget.TrackTemplate is not null;

    /// <inheritdoc/>
    protected override bool HasThumbVisual => Widget.ThumbTemplate is not null || Widget.LowerThumbTemplate is not null || Widget.UpperThumbTemplate is not null;

    /// <inheritdoc/>
    protected override UiAutomationActions AutomationActions => base.AutomationActions | UiAutomationActions.SetRange;

    /// <inheritdoc/>
    protected override UiNumericState? NumericState => new(Minimum, Maximum, Increment, null, Value.Lower, Value.Upper);

    /// <inheritdoc/>
    protected override double Minimum => Widget.Min;

    /// <inheritdoc/>
    protected override double Maximum => Widget.Max;

    /// <inheritdoc/>
    protected override double Increment => Widget.Step;

    /// <inheritdoc/>
    protected override UiOrientation Orientation => Widget.Orientation;

    /// <inheritdoc/>
    protected override bool Reversed => Widget.IsReversed;

    /// <inheritdoc/>
    protected override SRgba<float> TrackColor => UiStyleValues.StateColor(_appearance.Value.TrackColor!.Value, _appearance.Value.DisabledTrackColor, null, null, IsEffectivelyEnabled, HasAutomationActivePress, IsPointerOver);

    /// <inheritdoc/>
    protected override SRgba<float> ThumbColor => UiStyleValues.StateColor(_appearance.Value.ThumbColor!.Value, _appearance.Value.DisabledThumbColor, _appearance.Value.PressedThumbColor, _appearance.Value.HoverThumbColor, IsEffectivelyEnabled, HasAutomationActivePress, IsPointerOver);

    /// <inheritdoc/>
    protected override float CornerRadius => _appearance.Value.CornerRadius!.Value;

    /// <inheritdoc/>
    protected override double ActiveValue => _upper ? Value.Upper : Value.Lower;

    /// <inheritdoc/>
    protected override IEnumerable<double> ThumbValues => [Value.Lower, Value.Upper];

    /// <inheritdoc/>
    protected override bool HasThumbVisualAt(int index) => Widget.ThumbTemplate is not null || (index == 0 ? Widget.LowerThumbTemplate : Widget.UpperThumbTemplate) is not null;

    /// <inheritdoc/>
    protected override UiElementContent? BuildContent(Lumyte.UI.Widget next, UiElementBuildContext context)
    {
        var proposed = (ControlWidget)next;
        if (proposed.TrackTemplate is null && proposed.ThumbTemplate is null && proposed.LowerThumbTemplate is null && proposed.UpperThumbTemplate is null)
        {
            return null;
        }

        SliderScale.Validate(proposed.Min, proposed.Max, proposed.Step);
        if (!double.IsFinite(proposed.Value.Lower) || !double.IsFinite(proposed.Value.Upper) || proposed.Value.Lower > proposed.Value.Upper || !Enum.IsDefined(proposed.Orientation))
        {
            throw new ArgumentOutOfRangeException(nameof(proposed.Value));
        }

        SliderRange value = ReferenceEquals(proposed, Widget) ? Value : Adopt(proposed);
        var parts = new List<VisualPart>();
        if (proposed.TrackTemplate is { } track)
        {
            parts.Add(new("track", track(new(value.Lower, false)), size => (size, System.Numerics.Vector2.Zero)));
        }

        if ((proposed.LowerThumbTemplate ?? proposed.ThumbTemplate) is { } lower)
        {
            parts.Add(ControlVisuals.ThumbPart("lower", lower(new(value.Lower, false)), value.Lower, proposed.Min, proposed.Max, proposed.Orientation, proposed.IsReversed));
        }

        if ((proposed.UpperThumbTemplate ?? proposed.ThumbTemplate) is { } upper)
        {
            parts.Add(ControlVisuals.ThumbPart("upper", upper(new(value.Upper, true)), value.Upper, proposed.Min, proposed.Max, proposed.Orientation, proposed.IsReversed));
        }

        return parts.Count == 0 ? null : new UiElementContent(new ControlVisuals(parts.ToArray()), ownsContent: true);
    }

    /// <inheritdoc/>
    protected override UiInputResult OnInput(in UiInputContext context)
    {
        if (context.Input is UiSetNumericInput input)
        {
            ControlWidget declaration = Widget;
            if ((!context.RequestFocus() && declaration.Focusable) || !IsMounted || (declaration.Focusable && !context.IsFocused) || !ReferenceEquals(declaration, Widget))
            {
                return UiInputResult.StopPropagation;
            }

            SliderRange accepted = new(SliderScale.Snap(input.Value, Minimum, Maximum, Increment), SliderScale.Snap(input.Upper!.Value, Minimum, Maximum, Increment));
            if (accepted != Value)
            {
                Value = accepted;
                RefreshVisualContent();
                InvalidateDrawing();
                Widget.OnChanged?.Invoke(accepted);
            }

            return UiInputResult.Handled;
        }

        return base.OnInput(in context);
    }

    /// <inheritdoc/>
    protected override Action? PrepareUpdate(ControlWidget next, UiElementUpdateContext context)
    {
        Action? appearance = _appearance.Prepare(context, next.Style, InvalidateAppearance);
        if (ReferenceEquals(next, Widget) || (appearance is not null && next.Value == Widget.Value && next.Min == Widget.Min && next.Max == Widget.Max && next.Step == Widget.Step && next.Orientation == Widget.Orientation && next.IsReversed == Widget.IsReversed))
        {
            return appearance;
        }

        SliderRange value = Adopt(next);
        context.CancelInput();
        return () =>
        {
            appearance?.Invoke();
            Value = value;
            InvalidateDrawing();
        };
    }

    /// <inheritdoc/>
    protected override void SelectOtherThumb() => _upper = !_upper;

    /// <inheritdoc/>
    protected override void SelectThumb(double fraction)
    {
        double lower = SliderScale.Fraction(Value.Lower, Minimum, Maximum);
        double upper = SliderScale.Fraction(Value.Upper, Minimum, Maximum);
        double a = Math.Abs(fraction - lower);
        double b = Math.Abs(fraction - upper);
        if (a != b)
        {
            _upper = b < a;
        }
    }

    /// <inheritdoc/>
    protected override void Accept(double value)
    {
        SliderRange accepted = _upper ? new(Value.Lower, Math.Max(Value.Lower, value)) : new(Math.Min(value, Value.Upper), Value.Upper);
        if (accepted == Value)
        {
            return;
        }

        Value = accepted;
        RefreshVisualContent();
        InvalidateDrawing();
        Widget.OnChanged?.Invoke(accepted);
    }

    /// <inheritdoc/>
    protected override void Committed() => Widget.OnCommitted?.Invoke(Value);

    private static SliderRange Adopt(ControlWidget widget) => new(Math.Clamp(widget.Value.Lower, widget.Min, widget.Max), Math.Clamp(widget.Value.Upper, widget.Min, widget.Max));

    private void RefreshVisualContent()
    {
        if (HasThumbVisual || HasTrackVisual)
        {
            InvalidateContent();
            InvalidateLayout();
        }
    }

    private void InvalidateAppearance()
    {
        InvalidateLayout();
        InvalidateDrawing();
    }
}
