using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Windowing;
using Xunit;
using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks the standard compositor shares local content, not whole direct recordings.</summary>
public sealed partial class HostedRetainedDrawingTests
{
    private static DrawingSceneEntry2D[] Entries(DrawingSnapshot2D snapshot) => ((IDrawingSceneSource2D)snapshot).Entries.ToArray();

    private static SRgba<float> Color(DrawingSceneEntry2D entry) => Assert.IsType<SolidPaintNode2D>(Assert.IsType<FillRectCommand2D>(entry.Content.Commands.Single()).Paint.Root).Color;

    private static UiSurface Surface(Widget widget)
    {
        var surface = new UiSurface(widget);
        surface.SetViewport(new(20, 10));
        return surface;
    }

    private static UiHostedDrawingSource Source()
    {
        var state = new UiWindowSourceSnapshot(1, null, new(20, 10), Vector2.One, true, true, false, Guid.NewGuid());
        return new(() => state);
    }

    private static UiWindowPresentationView View(UiHostedDrawingSource source) => new(new(source.SourceId, 1), source.SourceId, UiWindowRole.Normal, new(0, 0, 20, 10), new(0, 0, 20, 10), Vector2.One, 1, true);

    private static DrawingSnapshot2D Frame(UiHostedDrawingSource source, ulong generation = 0)
    {
        DrawingSnapshot2D frame = source.RecordRetainedFrame(generation);
        source.CompleteFrame();
        return frame;
    }

    private sealed class ImagePanel(object key) : Definitions.Panel
    {
        protected override UiElement CreateElement() => new ImageElement(this, key);
    }

    private sealed class ImageElement(ImagePanel widget, object key) : PanelElement(widget), IUiImageLayerSource
    {
        public object ImageLayerKey => key;

        public IUiImageLayer CreateImageLayer(IGraphicDevice device) => throw new InvalidOperationException("Recording must not allocate GPU resources.");

        protected override void OnRecord(DrawingCanvas2D canvas)
        {
            if (!IsRecordingImageLayer)
            {
                canvas.FillRect(new(0, 0, Size.X, Size.Y), new SRgba<float>(0, 0, 1, 1));
            }
        }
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

    private sealed class ValidationPanel(Action validate) : Definitions.Panel
    {
        protected override UiElement CreateElement() => new ValidationElement(this, validate);
    }

    private sealed class ValidationElement(ValidationPanel widget, Action validate) : PanelElement(widget)
    {
        protected override void ValidateRetainedDrawing() => validate();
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
