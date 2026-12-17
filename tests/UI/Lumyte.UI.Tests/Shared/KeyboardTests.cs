using Lumyte.Input.Abstractions;
using Xunit;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Tests;

/// <summary>Checks generic focus and key routing, traversal, ownership and component activation.</summary>
public sealed partial class KeyboardTests : UiElementTestBase
{
    private static Lumyte.UI.Controls.Compose.Definitions.Button MakeButton(Action? callback = null) => Button(onClick: callback)[Panel(width: 20, height: 10)];

    private static bool KeyDown(UiSurface surface, Key key, bool repeat = false, UiModifiers modifiers = UiModifiers.None) =>
        surface.Dispatch(new UiKeyInput(key, true, repeat, modifiers));

    private static bool KeyUp(UiSurface surface, Key key) => surface.Dispatch(new UiKeyInput(key, false));

    private static bool Pointer(UiSurface surface, UiPointerPhase phase, float x, float y) =>
        surface.Dispatch(new UiPointerInput(0, phase, new(x, y)));

    private static void Tab(UiSurface surface, bool reverse = false)
    {
        Assert.True(KeyDown(surface, Key.Tab, modifiers: reverse ? UiModifiers.Shift : UiModifiers.None));
        Assert.True(KeyUp(surface, Key.Tab));
    }

    private UiSurface Surface(Widget root)
    {
        UiSurface surface = Mount(root);
        surface.SetViewport(new(100, 100));
        surface.UpdateLayout();
        return surface;
    }

    private sealed record TextCommit(string Text) : UiInput;

    private sealed class Control : CoreCompose.Definitions.Panel
    {
        public Func<UiInputContext, UiInputResult>? Handle { get; set; }

        protected override UiElement CreateElement() => new ControlElement(this);
    }

    private sealed class ControlElement(Control widget) : PanelElement(widget)
    {
        protected override UiInputResult OnInput(in UiInputContext context) => ((Control)Widget).Handle?.Invoke(context) ?? UiInputResult.Unhandled;
    }

    private sealed class ClosingButton : Lumyte.UI.Controls.Compose.Definitions.Button
    {
        public Action? Acquired { get; set; }

        protected override UiElement CreateElement() => new ClosingElement(this);
    }

    private sealed class ClosingElement(ClosingButton widget) : ButtonElement(widget)
    {
        protected override void OnPointerCaptureChanged(UiPointerCaptureState state)
        {
            base.OnPointerCaptureChanged(state);
            if (state.IsCaptured)
            {
                ((ClosingButton)Widget).Acquired?.Invoke();
            }
        }
    }

    private sealed class EqualControl : CoreCompose.Definitions.Panel
    {
        public override bool Equals(object? obj) => obj is EqualControl;

        public override int GetHashCode() => 0;
    }

    private sealed class SelectionPanel : CoreCompose.Definitions.Panel
    {
        public Widget[]? Selection { get; private set; }

        public SelectionElement? Runtime { get; private set; }

        public void Select(params Widget[] children)
        {
            Selection = children;
            Runtime?.RefreshInput();
        }

        protected override UiElement CreateElement() => Runtime = new(this);
    }

    private sealed class SelectionElement(SelectionPanel widget) : PanelElement(widget)
    {
        public void RefreshInput() => InvalidateInput();

        protected override IEnumerable<UiElement> GetInputChildren() => ((SelectionPanel)Widget).Selection is { } selected
            ? selected.Select(child => Children.FirstOrDefault(element => ReferenceEquals(element.Widget, child)) ?? child.CreateInstance())
            : base.GetInputChildren();
    }
}
