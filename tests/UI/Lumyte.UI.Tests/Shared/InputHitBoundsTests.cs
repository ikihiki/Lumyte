using System.Numerics;
using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Tests;

/// <summary>Checks subtree bounds preserve hit testing with overflow, clipping and runtime input changes.</summary>
public sealed partial class InputHitBoundsTests
{
    private static UiSurface Surface(Widget root)
    {
        var surface = new UiSurface(root);
        surface.SetViewport(new(100, 100));
        surface.UpdateLayout();
        return surface;
    }

    private static bool Down(UiSurface surface, Vector2 position) => surface.Dispatch(new UiPointerInput(0, UiPointerPhase.Down, position));

    private sealed class Target : Definitions.Widget
    {
        public TargetElement Runtime { get; private set; } = null!;

        public int Hits => Runtime.Hits;

        protected override UiElement CreateElement() => Runtime = new(this);
    }

    private sealed class TargetElement(Target widget) : UiElement<Target>(widget)
    {
        public int Hits { get; private set; }

        protected override UiInputResult OnInput(in UiInputContext context)
        {
            if (context.Input is UiPointerInput { Phase: UiPointerPhase.Down })
            {
                Hits++;
                return UiInputResult.Handled;
            }

            return UiInputResult.Unhandled;
        }
    }

    private sealed class OffsetPanel(Vector2 offset) : Definitions.Panel
    {
        public Vector2 Offset { get; private set; } = offset;

        public Widget[]? Selection { get; private set; }

        public OffsetElement? Runtime { get; private set; }

        public void MoveTo(Vector2 position)
        {
            Offset = position;
            Runtime?.RefreshLayout();
        }

        public void Select(params Widget[] children)
        {
            Selection = children;
            Runtime?.RefreshInput();
        }

        protected override UiElement CreateElement() => Runtime = new(this);
    }

    private sealed class OffsetElement(OffsetPanel widget) : UiElement<OffsetPanel>(widget)
    {
        public void RefreshLayout() => InvalidateLayout();

        public void RefreshInput() => InvalidateInput();

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            foreach (UiElement child in GetChildren(Widget.Children))
            {
                LayoutChild(child, new UiBoxConstraints(0, float.PositiveInfinity, 0, float.PositiveInfinity));
                SetChildOffset(child, Widget.Offset);
            }

            return constraints.Constrain(Vector2.Zero);
        }

        protected override IEnumerable<UiElement> GetInputChildren() => Widget.Selection is { } selection
            ? selection.Select(child => Children.FirstOrDefault(element => ReferenceEquals(element.Widget, child)) ?? child.CreateInstance())
            : base.GetInputChildren();
    }
}
