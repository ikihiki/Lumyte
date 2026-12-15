using System.Numerics;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Tests;

/// <summary>Checks successful layout reuse and invalidation without per-pass node objects.</summary>
public sealed partial class LayoutCacheTests
{
    private sealed class Probe(Vector2 desired) : Widget
    {
        internal Vector2 Desired { get; } = desired;

        internal ProbeElement Runtime { get; private set; } = null!;

        protected override UiElement CreateElement() => Runtime = new(this);
    }

    private sealed class ProbeElement(Probe widget) : UiElement<Probe>(widget)
    {
        private Vector2 _desired = widget.Desired;

        internal int Calls { get; private set; }

        internal void ChangeSize(Vector2 desired)
        {
            _desired = desired;
            InvalidateLayout();
        }

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            Calls++;
            return constraints.Constrain(_desired);
        }
    }

    private sealed class Container : Widget
    {
        internal Container(Widget child)
        {
            Content = CreateChildren();
            Content.Initialize(child);
        }

        internal WidgetChildren Content { get; }

        internal ContainerElement Runtime { get; private set; } = null!;

        protected override UiElement CreateElement() => Runtime = new(this);
    }

    private sealed class ContainerElement(Container widget) : UiElement<Container>(widget)
    {
        private int _mode;

        internal int Calls { get; private set; }

        internal void ChangeMode(int mode)
        {
            _mode = mode;
            InvalidateLayout();
        }

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            Calls++;
            UiElement child = GetChildren(Widget.Content)[0];
            Vector2 size = LayoutChild(child, constraints.Loosen());
            if (_mode == 1)
            {
                LayoutChild(child, constraints.Loosen());
            }

            if (_mode != 3)
            {
                SetChildOffset(child, Vector2.Zero);
            }

            if (_mode == 2)
            {
                SetChildOffset(child, Vector2.Zero);
            }

            if (_mode == 4)
            {
                throw new InvalidOperationException("Parent failed after reading a cached child.");
            }

            return constraints.Constrain(size);
        }
    }
}
