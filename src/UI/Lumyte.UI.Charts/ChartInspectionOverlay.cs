using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Mathematics.Colors;

namespace Lumyte.UI.Charts;

internal sealed class ChartInspectionOverlay(ChartInspectionState state) : Lumyte.UI.Compose.Definitions.Widget
{
    internal ChartInspectionState State { get; } = state;

    protected override UiElement CreateElement() => new Element(this);

    private sealed class Element(ChartInspectionOverlay widget) : UiElement<ChartInspectionOverlay>(widget)
    {
        protected override bool CacheRetainedDrawing => true;

        protected override bool CanReceiveFocus => false;

        protected override bool HitTestSelf(Vector2 localPosition) => false;

        protected override UiInvalidation CompareConfiguration(ChartInspectionOverlay previous, ChartInspectionOverlay next) => UiInvalidation.None;

        protected override void OnMounted() => Widget.State.Changed += InvalidateDrawing;

        protected override void OnUnmounted() => Widget.State.Changed -= InvalidateDrawing;

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints) => constraints.Constrain(new(320, 160));

        protected override void OnRecord(DrawingCanvas2D canvas)
        {
            ChartInspectionState state = Widget.State;
            if (state.Selection is null || state.Label is not { } label || state.Plot.Width <= 0 || state.Plot.Height <= 0)
            {
                return;
            }

            Rect2D plot = state.Plot;
            Vector2 point = state.Position;
            canvas.Save();
            try
            {
                canvas.ClipRect(plot);
                var stroke = new StrokeStyle2D { Width = 1 };
                var color = new SRgba<float>(0.25f, 0.25f, 0.25f, 0.75f);
                canvas.DrawLine(new(point.X, plot.Y), new(point.X, plot.Y + plot.Height), color, stroke);
                canvas.DrawLine(new(plot.X, point.Y), new(plot.X + plot.Width, point.Y), color, stroke);
                canvas.FillCircle(point, 4, color);
                float width = Math.Min(plot.Width, label.AdvanceBounds.Width + 12);
                float height = Math.Min(plot.Height, label.AdvanceBounds.Height + 8);
                float x = Math.Clamp(point.X + 10, plot.X, plot.X + plot.Width - width);
                float y = Math.Clamp(point.Y - height - 10, plot.Y, plot.Y + plot.Height - height);
                canvas.FillRect(new(x, y, width, height), SRgba<float>.White);
                canvas.DrawText(label, new(x + 6, y + 4));
            }
            finally
            {
                canvas.Restore();
            }
        }
    }
}
