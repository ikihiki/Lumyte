using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Tests;

/// <summary>Checks opt-in retained recording without a second UI ownership tree.</summary>
public sealed partial class RetainedDrawingTests
{
    private sealed class Interleaved : Widget
    {
        internal Interleaved(Widget child)
        {
            Content = CreateChildren();
            Content.Initialize(child);
        }

        internal WidgetChildren Content { get; }

        internal List<string> Events { get; } = [];

        protected override UiElement CreateElement() => new InterleavedElement(this);
    }

    private sealed class InterleavedElement(Interleaved widget) : UiElement<Interleaved>(widget)
    {
        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            foreach (UiElement child in GetChildren(Widget.Content))
            {
                LayoutChild(child, constraints.Loosen());
                SetChildOffset(child, Vector2.Zero);
            }

            return constraints.Constrain(Vector2.Zero);
        }

        protected override void RecordOverride(DrawingCanvas2D canvas)
        {
            Widget.Events.Add("before");
            canvas.Translate(new(3, 4));
            canvas.FillRect(new(0, 0, 2, 2), new SRgba<float>(1, 0, 0, 1));
            foreach (UiElement child in GetChildren(Widget.Content))
            {
                RecordChild(child, canvas);
            }

            canvas.FillRect(new(0, 0, 2, 2), new SRgba<float>(0, 0, 1, 1));
            Widget.Events.Add("after");
        }
    }

    private sealed class Probe(bool cache) : Widget
    {
        internal bool Cache { get; } = cache;

        internal ProbeElement Runtime { get; private set; } = null!;

        protected override UiElement CreateElement() => Runtime = new(this);
    }

    private sealed class ProbeElement(Probe widget) : UiElement<Probe>(widget)
    {
        internal int Calls { get; private set; }

        protected override bool CacheRetainedDrawing => Widget.Cache;

        internal void Change() => InvalidateDrawing();

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints) => constraints.Constrain(new(10, 10));

        protected override void OnRecord(DrawingCanvas2D canvas)
        {
            Calls++;
            canvas.FillRect(new(0, 0, Size.X, Size.Y), new SRgba<float>(1, 0, 0, 1));
        }
    }
}
