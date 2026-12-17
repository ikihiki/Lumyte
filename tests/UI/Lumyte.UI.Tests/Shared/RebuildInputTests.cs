namespace Lumyte.UI.Tests;

/// <summary>Checks input and logical identity integrate with the foundational tree reconciliation.</summary>
public sealed partial class RebuildInputTests : UiElementTestBase
{
    private UiSurface Surface(Lumyte.UI.Widget root)
    {
        UiSurface surface = Mount(root);
        surface.SetViewport(new(100, 100));
        surface.UpdateLayout();
        return surface;
    }

    private sealed class ClosingButton : Lumyte.UI.Controls.Compose.Definitions.Button
    {
        internal Action? Closed { get; set; }

        protected override UiElement CreateElement() => new ClosingElement(this);
    }

    private sealed class ClosingElement(ClosingButton widget) : ButtonElement(widget)
    {
        protected override void OnPointerCaptureChanged(UiPointerCaptureState state)
        {
            base.OnPointerCaptureChanged(state);
            if (!state.IsCaptured)
            {
                ((ClosingButton)Widget).Closed?.Invoke();
            }
        }
    }

    private sealed class CancelButton : Lumyte.UI.Controls.Compose.Definitions.Button
    {
        internal bool Cancel { get; init; }

        protected override UiElement CreateElement() => new CancelElement(this);
    }

    private sealed class CancelElement(CancelButton widget) : ButtonElement(widget)
    {
        protected override Action? PrepareUpdate(Lumyte.UI.Controls.Compose.Definitions.Button next, UiElementUpdateContext context)
        {
            if (((CancelButton)next).Cancel)
            {
                context.CancelInput();
            }

            return null;
        }
    }
}
