using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Windowing;
using Xunit;
using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks retained CPU commands preserve fresh frame receipts and dependency invalidation.</summary>
public sealed partial class RetainedValidationTests
{
    private static SRgba<float> Color(DrawingCommand2D command) => Assert.IsType<SolidPaintNode2D>(Assert.IsType<FillRectCommand2D>(command).Paint.Root).Color;

    private static UiSurface Surface(Widget root)
    {
        var surface = new UiSurface(root);
        surface.SetViewport(new(20, 10));
        return surface;
    }

    private static UiHostedDrawingSource Source()
    {
        var state = new UiWindowSourceSnapshot(1, null, new(20, 10), Vector2.One, true, true, false, Guid.NewGuid());
        return new(() => state);
    }

    private static UiWindowPresentationView View(UiHostedDrawingSource source) => new(new(source.SourceId, 1), source.SourceId, UiWindowRole.Normal, new(0, 0, 20, 10), new(0, 0, 20, 10), Vector2.One, 1, true);

    private static DrawingCommand2D[] Frame(UiHostedDrawingSource source, ulong generation = 0)
    {
        using DrawingSnapshot2D snapshot = source.RecordRetainedFrame(generation);
        source.CompleteFrame();
        return ((IDrawingSceneSource2D)snapshot).Entries.SelectMany(entry => entry.Content.Commands).ToArray();
    }

    private sealed class DynamicHost : IUiVisualHost
    {
        public bool CanPresent => true;

        public UiMotionOptions Motion { get; } = new();

        internal int Calls { get; private set; }

        public bool Record(UiElement widget, DrawingCanvas2D canvas)
        {
            Calls++;
            return false;
        }
    }

    private sealed class CustomPanel(Action record) : Definitions.Panel
    {
        protected override UiElement CreateElement() => new CustomElement(this, record);
    }

    private sealed class CustomElement(CustomPanel widget, Action record) : PanelElement(widget)
    {
        protected override void OnRecord(DrawingCanvas2D canvas) => record();
    }
}
