using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace C1.PublicConsumer.Tests;

/// <summary>Exercises generated actions across the public assembly boundary.</summary>
public sealed partial class BoxModifierTests
{
    private sealed class OffsetParent : Definitions.Panel
    {
        internal OffsetParent(Widget child)
        {
            Children.Initialize(child);
        }

        protected override UiElement CreateElement() => new OffsetParentElement(this);
    }

    private sealed class OffsetParentElement(OffsetParent widget) : PanelElement(widget)
    {
        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            UiElement child = GetChildren(Widget.Children)[0];
            LayoutChild(child, constraints.Loosen());
            SetChildOffset(child, new(float.MaxValue, 0));
            return constraints.Constrain(Vector2.Zero);
        }
    }

    private sealed class FailingWidget : Widget
    {
        internal bool Reject { get; init; }

        protected override UiElement CreateElement() => new FailingElement(this);

        private sealed class FailingElement(FailingWidget widget) : UiElement<FailingWidget>(widget)
        {
            protected override Action? PrepareUpdate(FailingWidget next, UiElementUpdateContext context) => next.Reject ? throw new InvalidOperationException("Rejected") : null;
        }
    }

    private sealed class InspectCanvas : DrawingCanvas2D
    {
        internal Matrix3x2 CurrentTransform => State.Transform;

        internal DrawList2D End() => CompleteRecording();
    }

    private sealed class BodyWidget : Widget
    {
        internal Vector2 RecordOrigin { get; private set; }

        internal Vector2 BodySize { get; private set; }

        internal Vector2? Pointer { get; private set; }

        protected override UiElement CreateElement() => new BodyElement(this);

        private sealed class BodyElement(BodyWidget widget) : UiElement<BodyWidget>(widget)
        {
            protected override Vector2 LayoutOverride(UiBoxConstraints constraints) => constraints.Constrain(Vector2.Zero);

            protected override void OnRecord(DrawingCanvas2D canvas)
            {
                Widget.RecordOrigin = Vector2.Transform(Vector2.Zero, ((InspectCanvas)canvas).CurrentTransform);
                Widget.BodySize = ContentSize;
                canvas.FillRect(new(0, 0, ContentSize.X, ContentSize.Y), new SRgba<float>(1, 0, 0, 1));
            }

            protected override UiInputResult OnInput(in UiInputContext context)
            {
                Widget.Pointer = context.PointerPosition;
                return UiInputResult.Handled;
            }
        }
    }

    private sealed class MeasureWidget : Widget
    {
        internal int Calls { get; private set; }

        protected override UiElement CreateElement() => new MeasureElement(this);

        private sealed class MeasureElement(MeasureWidget widget) : UiElement<MeasureWidget>(widget)
        {
            protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
            {
                Widget.Calls++;
                return constraints.Constrain(new(constraints.MaxWidth, constraints.MaxWidth * 2));
            }
        }
    }
}
