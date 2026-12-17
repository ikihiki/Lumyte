using System.Numerics;
using WidgetDefinition = Lumyte.UI.Widget;

namespace Lumyte.UI.ControlPrimitives;

/// <summary>Owns button activation independently of any standard declaration or appearance.</summary>
/// <typeparam name="TWidget">The component declaration.</typeparam>
/// <param name="widget">The initial declaration.</param>
public abstract class ButtonElementBase<TWidget>(TWidget widget) : UiElement<TWidget>(widget)
    where TWidget : WidgetDefinition
{
    private readonly UiActivationRecognizer _activation = new();

    /// <summary>Gets a value indicating whether pointer or keyboard activation is held.</summary>
    public bool IsPressed => _activation.IsPressed;

    /// <summary>Gets the current display state without exposing mutable interaction storage.</summary>
    public ButtonVisualState VisualState => new(IsEffectivelyEnabled, IsPressed, IsPointerOver, ReferenceEquals(Surface?.FocusedElement, this));

    /// <summary>Gets the callback from the latest adopted declaration.</summary>
    protected abstract Action? Click { get; }

    /// <summary>Gets the ordinary content slot; decorations are not interactive descendants.</summary>
    protected abstract WidgetChildren ContentSlot { get; }

    /// <inheritdoc/>
    protected override UiAutomationActions AutomationActions => base.AutomationActions | UiAutomationActions.Click;

    /// <inheritdoc/>
    protected override bool IsAutomationPressed => IsPressed;

    /// <inheritdoc/>
    protected override bool HasAutomationActivePress => _activation.HasActivePress;

    /// <inheritdoc/>
    protected override IEnumerable<UiElement> GetInputChildren() => GetChildren(ContentSlot);

    /// <inheritdoc/>
    protected override IEnumerable<UiElement> GetAutomationChildren() => GetChildren(ContentSlot);

    /// <inheritdoc/>
    protected override UiInputResult OnProbePointerDown(Vector2 localPosition) =>
        IsInsideInputBody(localPosition) ? UiInputResult.Handled : UiInputResult.StopPropagation;

    /// <inheritdoc/>
    protected override UiInputResult OnInput(in UiInputContext context)
    {
        if (context.Input is UiFocusChangedInput)
        {
            OnVisualStateChanged();
        }

        bool before = IsPressed;
        try
        {
            return _activation.HandleInput(in context, context.Input is UiPointerInput { Phase: UiPointerPhase.Down } && context.PointerPosition is { } position ? OnProbePointerDown(position) : UiInputResult.Unhandled, Activate);
        }
        finally
        {
            if (before != IsPressed)
            {
                OnVisualStateChanged();
            }
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureChanged(UiPointerCaptureState state)
    {
        bool before = IsPressed;
        _activation.PointerCaptureChanged(state);
        if (before != IsPressed)
        {
            OnVisualStateChanged();
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerOverChanged(bool isOver) => OnVisualStateChanged();

    /// <inheritdoc/>
    protected override void OnEnabledEnvironmentChanged() => OnVisualStateChanged();

    /// <summary>Observes a changed activation appearance without replacing this instance.</summary>
    protected virtual void OnVisualStateChanged() => InvalidateDrawing();

    private void Activate() => Click?.Invoke();
}
