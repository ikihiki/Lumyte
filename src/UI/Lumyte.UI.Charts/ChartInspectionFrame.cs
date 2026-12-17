using System.Numerics;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Charts;

internal sealed class ChartInspectionFrame : Lumyte.UI.Compose.Definitions.Panel
{
    internal ChartInspectionFrame(Widget body, Widget overlay)
    {
        Children.Initialize(body, overlay);
    }

    protected override UiElement CreateElement() => new Element(this);

    private sealed class Element(ChartInspectionFrame widget) : UiElement<ChartInspectionFrame>(widget)
    {
        protected override UiInvalidation CompareConfiguration(ChartInspectionFrame previous, ChartInspectionFrame next) => UiInvalidation.None;

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            Vector2 size = constraints.Constrain(new(320, 160));
            foreach (UiElement child in Children)
            {
                LayoutChild(child, new(size.X, size.X, size.Y, size.Y));
                SetChildOffset(child, Vector2.Zero);
            }

            return size;
        }
    }
}
