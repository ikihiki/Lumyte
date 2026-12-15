using System.Numerics;
using static Lumyte.UI.Compose;

namespace Lumyte.UI.Tests;

/// <summary>Checks component-defined input handling without a concrete control dependency in the surface.</summary>
public sealed partial class InputRoutingTests : UiElementTestBase
{
    private static bool Send(UiSurface surface, UiPointerPhase phase, Vector2 position, long id = 0) =>
        surface.Dispatch(new UiPointerInput(id, phase, position));

    private UiSurface Surface(Definitions.Widget root)
    {
        UiSurface surface = Mount(root);
        surface.SetViewport(new(100, 100));
        surface.UpdateLayout();
        return surface;
    }

    private sealed record CommitText(string Text) : UiInput;

    private sealed class Control : Definitions.Panel
    {
        public Func<UiInputContext, UiInputResult>? Handle { get; set; }

        public Action<UiPointerCaptureState>? CaptureChanged { get; set; }

        protected override UiElement CreateElement() => new ControlElement(this);
    }

    private sealed class ControlElement(Control widget) : PanelElement(widget)
    {
        protected override UiInputResult OnInput(in UiInputContext context) => ((Control)Widget).Handle?.Invoke(context) ?? UiInputResult.Unhandled;

        protected override void OnPointerCaptureChanged(UiPointerCaptureState state) => ((Control)Widget).CaptureChanged?.Invoke(state);
    }
}
