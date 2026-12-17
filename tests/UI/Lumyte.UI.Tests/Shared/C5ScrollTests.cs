using System.Numerics;

namespace Lumyte.UI.Tests;

/// <summary>Verifies viewport geometry, nested residuals and controller lifetime.</summary>
public sealed partial class C5ScrollTests
{
    private sealed class Probe(Func<UiBoxConstraints, Vector2> layout) : Lumyte.UI.Widget
    {
        protected override UiElement CreateElement() => new ProbeElement(this, layout);
    }

    private sealed class ProbeElement(Probe widget, Func<UiBoxConstraints, Vector2> layout) : UiElement<Probe>(widget)
    {
        protected override Vector2 LayoutOverride(UiBoxConstraints constraints) => layout(constraints);
    }

    private sealed class ReentryWidget(Action callback) : Lumyte.UI.Widget
    {
        internal Action Callback { get; } = callback;

        protected override UiElement CreateElement() => new ReentryElement(this);
    }

    private sealed class ReentryElement(ReentryWidget widget) : UiElement<ReentryWidget>(widget)
    {
        protected override void OnMounted() => Widget.Callback();

        protected override void OnWidgetUpdated(ReentryWidget previous) => Widget.Callback();
    }

    private sealed class RejectPreparationWidget : Lumyte.UI.Widget
    {
        protected override UiElement CreateElement() => new RejectPreparationElement(this);
    }

    private sealed class RejectPreparationElement(RejectPreparationWidget widget) : UiElement<RejectPreparationWidget>(widget)
    {
        protected override Action? PrepareUpdate(RejectPreparationWidget next, UiElementUpdateContext context) => throw new InvalidOperationException("prepare");
    }
}
