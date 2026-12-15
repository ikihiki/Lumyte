using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Tests;

/// <summary>Exercises idle owned-content refresh, rollback, and reentrant invalidation.</summary>
public sealed partial class TemplateContentTests
{
    private sealed class Host : Widget
    {
        internal Widget? FixedRoot { get; init; }

        protected override UiElement CreateElement() => new HostElement(this);
    }

    private sealed class HostElement(Host widget) : UiElement<Host>(widget)
    {
        internal int Evaluations { get; private set; }

        internal Action? DuringBuild { get; set; }

        internal Action? DuringRecord { get; set; }

        internal void Request() => InvalidateContent();

        protected override UiElementContent? BuildContent(Widget next, UiElementBuildContext context)
        {
            Evaluations++;
            DuringBuild?.Invoke();
            return new(((Host)next).FixedRoot ?? Lumyte.UI.Compose.Rectangle(), ownsContent: true);
        }

        protected override void OnRecord(DrawingCanvas2D canvas) => DuringRecord?.Invoke();

        protected override UiInputResult OnInput(in UiInputContext context)
        {
            if (context.Input is UiPointerInput { Phase: UiPointerPhase.Down })
            {
                Request();
                Surface!.UpdateTree();
                return UiInputResult.Handled;
            }

            return UiInputResult.Unhandled;
        }

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            Vector2 size = constraints.Constrain(new(20));
            foreach (UiElement child in Children)
            {
                LayoutChild(child, UiBoxConstraints.Tight(size));
                SetChildOffset(child, Vector2.Zero);
            }

            return size;
        }
    }
}
