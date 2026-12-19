using System.Numerics;
using StepperWidget = Lumyte.UI.Controls.Compose.Definitions.Stepper;

namespace Lumyte.UI.Controls;

/// <summary>Owns a current step without validating or executing application work.</summary>
/// <param name="widget">The passive step sequence.</param>
public sealed class StepperElement(StepperWidget widget) : UiElement<StepperWidget>(widget)
{
    private NavigationItem[] _items = NavigationItems.Copy(widget.Items);

    /// <summary>Gets the accepted zero-based step, or -1 for an empty sequence.</summary>
    public int StepIndex { get; private set; } = Adopt(widget);

    internal static void Validate(StepperWidget declaration)
    {
        _ = NavigationItems.Copy(declaration.Items);
        ArgumentNullException.ThrowIfNull(declaration.StepTemplate);
        if (declaration.StepIndex < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(declaration));
        }
    }

    /// <inheritdoc/>
    protected override UiElementContent? BuildContent(Widget next, UiElementBuildContext context)
    {
        var declaration = (StepperWidget)next;
        Validate(declaration);
        NavigationItem[] items = ReferenceEquals(next, Widget) ? _items : NavigationItems.Copy(declaration.Items);
        int current = ReferenceEquals(next, Widget) ? StepIndex : Adopt(declaration);
        Widget[] buttons = items.Select((item, index) => (Widget)Compose.Button(key: item.Key, height: 28, automationName: item.Label, isEnabled: !declaration.IsReadOnly && index != current && (declaration.AllowFutureNavigation || index < current), variant: index == current ? ButtonVariant.Filled : ButtonVariant.Text, onClick: () => Navigate(declaration, index))[declaration.StepTemplate!(new(item, index, index == current, index < current))]).ToArray();
        return new UiElementContent(CoreCompose.Flex(orientation: UiOrientation.Horizontal, spacing: 4)[buttons]);
    }

    /// <inheritdoc/>
    protected override Action? PrepareUpdate(StepperWidget next, UiElementUpdateContext context)
    {
        Validate(next);
        if (ReferenceEquals(next, Widget))
        {
            return null;
        }

        NavigationItem[] items = NavigationItems.Copy(next.Items);
        int step = Adopt(next);
        context.CancelInput();
        return () =>
        {
            _items = items;
            StepIndex = step;
        };
    }

    /// <inheritdoc/>
    protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
    {
        Vector2 size = LayoutChild(Children[0], new(0, constraints.MaxWidth, 0, Math.Min(28, constraints.MaxHeight)));
        SetChildOffset(Children[0], Vector2.Zero);
        return constraints.Constrain(size);
    }

    private static int Adopt(StepperWidget declaration) => declaration.Items.Count == 0 ? -1 : Math.Clamp(declaration.StepIndex, 0, declaration.Items.Count - 1);

    private void Navigate(StepperWidget declaration, int step)
    {
        if (!IsMounted || !ReferenceEquals(Widget, declaration) || declaration.IsReadOnly || step < 0 || step >= _items.Length || step == StepIndex || (!declaration.AllowFutureNavigation && step > StepIndex))
        {
            return;
        }

        StepIndex = step;
        InvalidateContent();
        declaration.OnStepChanged?.Invoke(step);
    }
}
