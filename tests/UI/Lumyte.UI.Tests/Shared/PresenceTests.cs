namespace Lumyte.UI.Tests;

/// <summary>Checks presence state, layout, action gates and generation-safe presentation notifications.</summary>
public sealed partial class PresenceTests
{
    private static void Present(UiSurface surface)
    {
        surface.ConfirmVisualPresentation(surface.CaptureVisualPresentation());
        surface.DeliverVisualNotifications();
        surface.UpdateLayout();
    }

    private sealed class Host(UiMotionPolicy policy = UiMotionPolicy.Full) : IUiVisualHost
    {
        public bool CanPresent => true;

        public UiMotionOptions Motion { get; } = new() { Policy = policy };

        public bool Record(UiElement widget, Lumyte.Graphics.Drawing2D.DrawingCanvas2D canvas) => false;
    }
}
