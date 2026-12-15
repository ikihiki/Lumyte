using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using static Lumyte.UI.Compose;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks live retained drawings and transform-only paths without a GPU allocation.</summary>
public sealed partial class RetainedLayerTests
{
    private static void Draw(UiVisualLayer layer, Vector2 offset)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        layer.Draw(canvas, new(0, 0, 20, 10), new() { Offset = offset });
        _ = canvas.End();
    }

    private sealed class CountingDrawing(Action record, bool green) : Definitions.Widget
    {
        internal Action Record { get; } = record;

        internal bool Green { get; } = green;

        protected override UiElement CreateElement() => new CountingElement(this);
    }

    private sealed class CountingElement(CountingDrawing widget) : UiElement<CountingDrawing>(widget)
    {
        protected override bool SupportsTransitionCapture => true;

        protected override void OnRecord(DrawingCanvas2D canvas)
        {
            Widget.Record();
            canvas.FillRect(new(0, 0, Size.X, Size.Y), Widget.Green ? new SRgba<float>(0, 1, 0, 1) : new SRgba<float>(1, 0, 0, 1));
        }
    }

    private sealed class LiveDrawing(Action record) : Definitions.Widget
    {
        internal Action Record { get; } = record;

        protected override UiElement CreateElement() => new LiveElement(this);
    }

    private sealed class LiveElement(LiveDrawing widget) : UiElement<LiveDrawing>(widget)
    {
        protected override void OnRecord(DrawingCanvas2D canvas)
        {
            Widget.Record();
            canvas.FillRect(new(0, 0, Size.X, Size.Y), new SRgba<float>(1, 0, 0, 1));
        }
    }
}
