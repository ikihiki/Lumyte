using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using static Lumyte.UI.Compose;

namespace Lumyte.UI.Tests;

/// <summary>Checks one-pass layout allocation, finite math and transactional declarations.</summary>
public sealed partial class C4LayoutTests
{
    private static T Placed<T>(T widget, Action<Definitions.Widget> operation)
        where T : Definitions.Widget
    {
        operation(widget);
        return widget;
    }

    private sealed class PortalHost : Definitions.Panel
    {
        internal PortalHost()
        {
            Portal = CreatePortalChildren();
        }

        internal WidgetChildren Portal { get; }
    }

    private sealed class PresenceHost : IUiVisualHost
    {
        public bool CanPresent => true;

        public UiMotionOptions Motion { get; } = new();

        public bool Record(UiElement widget, DrawingCanvas2D canvas) => false;
    }

    private sealed class SlotObserver(WidgetChildren slot) : Definitions.Panel
    {
        protected override void ValidateDeclaration(UiWidgetValidationContext context) => context.GetSlotChildren(slot);
    }

    private sealed class WidthDependent : Definitions.Widget
    {
        internal int Calls { get; private set; }

        protected override UiElement CreateElement() => new WidthElement(this);

        private sealed class WidthElement(WidthDependent widget) : UiElement<WidthDependent>(widget)
        {
            protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
            {
                Widget.Calls++;
                return constraints.Constrain(new(constraints.MaxWidth, constraints.MaxWidth / 5));
            }
        }
    }

    private sealed class ExtraFlex : Definitions.Flex
    {
        public ExtraFlex()
        {
            Extra = CreateChildren();
        }

        internal WidgetChildren Extra { get; }
    }

    private sealed class ExtraGrid : Definitions.Grid
    {
        public ExtraGrid()
        {
            Extra = CreateChildren();
        }

        internal WidgetChildren Extra { get; }
    }

    private sealed class Probe(Vector2 desired, Action? duringLayout = null) : Definitions.Widget
    {
        private readonly Vector2 _desired = desired;
        private readonly Action? _duringLayout = duringLayout;

        internal UiElement Element { get; private set; } = null!;

        internal int Calls { get; private set; }

        internal UiBoxConstraints Constraints { get; private set; }

        protected override UiElement CreateElement() => Element = new ProbeElement(this);

        private sealed class ProbeElement(Probe widget) : UiElement<Probe>(widget)
        {
            protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
            {
                Widget.Calls++;
                Widget.Constraints = constraints;
                Widget._duringLayout?.Invoke();
                return constraints.Constrain(Widget._desired);
            }
        }
    }
}
