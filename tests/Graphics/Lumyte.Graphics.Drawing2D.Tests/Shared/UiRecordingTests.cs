using System.Numerics;
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Xunit;
using static Lumyte.UI.CoreCompose;
using Widget = Lumyte.UI.Widget;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks UI recording against immutable Drawing2D command snapshots across the library boundary.</summary>
public sealed partial class UiRecordingTests
{
    private static readonly SRgba<float> _red = new(1, 0, 0, 0.5f);
    private static readonly SRgba<float> _green = new(0, 1, 0, 0.5f);
    private static readonly SRgba<float> _blue = new(0, 0, 1, 0.5f);

    private static SRgba<float> Color(FillRectCommand2D command) => Assert.IsType<SolidPaintNode2D>(command.Paint.Root).Color;

    private static DrawList2D Record(UiSurface surface)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        return canvas.End();
    }

    private sealed class LayeredWidget : Widget
    {
        public LayeredWidget()
        {
            Foreground = CreateChildren();
            Embeddeds = CreateChildren();
        }

        public WidgetChildren Foreground { get; }

        public WidgetChildren Embeddeds { get; }

        protected override UiElement CreateElement() => new LayeredElement(this);
    }

    private sealed class LayeredElement(LayeredWidget widget) : UiElement<LayeredWidget>(widget)
    {
        public void TryRecord(UiElement child, DrawingCanvas2D canvas) => RecordChild(child, canvas);

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            foreach (UiElement child in GetChildren(Widget.Foreground).Concat(GetChildren(Widget.Embeddeds)))
            {
                LayoutChild(child, constraints.Loosen());
                SetChildOffset(child, Vector2.Zero);
            }

            return constraints.Constrain(Vector2.Zero);
        }

        protected override void RecordOverride(DrawingCanvas2D canvas)
        {
            foreach (UiElement child in GetChildren(Widget.Embeddeds))
            {
                RecordChild(child, canvas);
            }

            RecordSelf(canvas);
            foreach (UiElement child in GetChildren(Widget.Foreground))
            {
                RecordChild(child, canvas);
            }
        }

        protected override void OnRecord(DrawingCanvas2D canvas)
        {
            canvas.Translate(new(3, 4));
            canvas.FillRect(new(0, 0, 10, 10), _green);
        }
    }

    private sealed class PaintedButton : Lumyte.UI.Controls.Compose.Definitions.Button
    {
        protected override UiElement CreateElement() => new PaintedButtonElement(this);
    }

    private sealed class PaintedButtonElement(PaintedButton widget) : ButtonElement(widget)
    {
        protected override void OnRecord(DrawingCanvas2D canvas) => canvas.FillRect(new(0, 0, Size.X, Size.Y), _green);
    }

    private sealed class OffsetPanel(Vector2 offset) : Lumyte.UI.CoreCompose.Definitions.Panel
    {
        public Vector2 Offset { get; } = offset;

        protected override UiElement CreateElement() => new OffsetElement(this);
    }

    private sealed class OffsetElement(OffsetPanel widget) : UiElement<OffsetPanel>(widget)
    {
        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            foreach (UiElement child in GetChildren(Widget.Children))
            {
                LayoutChild(child, new UiBoxConstraints(0, float.PositiveInfinity, 0, float.PositiveInfinity));
                SetChildOffset(child, Widget.Offset);
            }

            return constraints.Constrain(Vector2.Zero);
        }
    }

    private sealed class CallbackPanel(Action<DrawingCanvas2D> callback) : Lumyte.UI.CoreCompose.Definitions.Panel
    {
        public CallbackElement Runtime { get; private set; } = null!;

        public int LayoutCalls => Runtime.LayoutCalls;

        public int RecordCalls => Runtime.RecordCalls;

        public Action<DrawingCanvas2D> Callback { get; } = callback;

        public Action? BeforeLayout { get; set; }

        protected override UiElement CreateElement() => Runtime = new(this);
    }

    private sealed class CallbackElement(CallbackPanel widget) : PanelElement(widget)
    {
        public int LayoutCalls { get; private set; }

        public int RecordCalls { get; private set; }

        private CallbackPanel Configuration => (CallbackPanel)Widget;

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            LayoutCalls++;
            Configuration.BeforeLayout?.Invoke();
            return base.LayoutOverride(constraints);
        }

        protected override void OnRecord(DrawingCanvas2D canvas)
        {
            RecordCalls++;
            Configuration.Callback(canvas);
        }
    }
}
