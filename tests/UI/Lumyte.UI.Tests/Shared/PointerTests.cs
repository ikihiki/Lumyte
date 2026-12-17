using System.Numerics;
using Xunit;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Tests;

/// <summary>Checks logical pointer routing, component-defined input traversal, capture and callback lifetime.</summary>
public sealed partial class PointerTests : UiElementTestBase
{
    private static Lumyte.UI.Controls.Compose.Definitions.Button MakeButton(Action? callback = null) => Button(onClick: callback)[Panel(width: 20, height: 10)];

    private static bool Send(UiSurface surface, UiPointerPhase phase, Vector2? position = null, long id = 0) =>
        surface.Dispatch(new UiPointerInput(id, phase, position ?? new(1, 1)));

    private static void Click(UiSurface surface)
    {
        Assert.True(Send(surface, UiPointerPhase.Down));
        Assert.True(Send(surface, UiPointerPhase.Up));
    }

    private UiSurface Surface(Widget root)
    {
        UiSurface surface = Mount(root);
        surface.SetViewport(new(100, 100));
        surface.UpdateLayout();
        return surface;
    }

    private sealed record UnknownInput : UiInput;

    private sealed class EqualButton : Lumyte.UI.Controls.Compose.Definitions.Button
    {
        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is EqualButton;

        /// <inheritdoc/>
        public override int GetHashCode() => 0;
    }

    private sealed class OffsetPanel(Vector2 offset) : CoreCompose.Definitions.Panel
    {
        public Vector2 Offset { get; private set; } = offset;

        public OffsetElement? Runtime { get; private set; }

        public void MoveTo(Vector2 position)
        {
            Offset = position;
            Runtime?.RefreshLayout();
        }

        protected override UiElement CreateElement() => Runtime = new(this);
    }

    private sealed class OffsetElement(OffsetPanel widget) : UiElement<OffsetPanel>(widget)
    {
        public void RefreshLayout() => InvalidateLayout();

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            Vector2 size = Vector2.Zero;
            foreach (UiElement child in GetChildren(Widget.Children))
            {
                size = Vector2.Max(size, LayoutChild(child, constraints.Loosen()));
                SetChildOffset(child, Widget.Offset);
            }

            return constraints.Constrain(size);
        }
    }

    private sealed class FaultPanel : CoreCompose.Definitions.Panel
    {
        public FaultElement Runtime { get; private set; } = null!;

        public int LayoutCalls => Runtime.LayoutCalls;

        public void FailNextLayout() => Runtime.FailNextLayout();

        protected override UiElement CreateElement() => Runtime = new(this);
    }

    private sealed class FaultElement(FaultPanel widget) : PanelElement(widget)
    {
        private bool _fail;

        public int LayoutCalls { get; private set; }

        public void FailNextLayout()
        {
            _fail = true;
            InvalidateLayout();
        }

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            LayoutCalls++;
            if (_fail)
            {
                throw new ArithmeticException("layout fixture");
            }

            return base.LayoutOverride(constraints);
        }
    }

    private sealed class ThrowingCaptureButton : Lumyte.UI.Controls.Compose.Definitions.Button
    {
        protected override UiElement CreateElement() => new ThrowingCaptureElement(this);
    }

    private sealed class ThrowingCaptureElement(ThrowingCaptureButton widget) : ButtonElement(widget)
    {
        protected override void OnPointerCaptureChanged(UiPointerCaptureState state)
        {
            base.OnPointerCaptureChanged(state);
            if (!state.IsCaptured)
            {
                throw new ArithmeticException("capture loss fixture");
            }
        }
    }

    private sealed class InputPanel : Widget
    {
        public InputPanel()
        {
            Embeddeds = CreateChildren();
            Foreground = CreateChildren();
        }

        public WidgetChildren Embeddeds { get; }

        public WidgetChildren Foreground { get; }

        public Widget[]? Selection { get; private set; }

        public Func<IEnumerable<Widget>>? Query { get; private set; }

        public InputElement? Runtime { get; private set; }

        public int InputQueries => Runtime?.InputQueries ?? 0;

        public void Select(params Widget[] children)
        {
            Selection = children;
            Runtime?.RefreshInput();
        }

        public void SetQuery(Func<IEnumerable<Widget>> query)
        {
            Query = query;
            Runtime?.RefreshInput();
        }

        protected override UiElement CreateElement() => Runtime = new(this);
    }

    private sealed class InputElement(InputPanel widget) : UiElement<InputPanel>(widget)
    {
        public int InputQueries { get; private set; }

        public void RefreshInput() => InvalidateInput();

        protected override IEnumerable<UiElement> GetInputChildren()
        {
            InputQueries++;
            if (Widget.Query is { } query)
            {
                return query()?.Select(Resolve)!;
            }

            return Widget.Selection is { } selection ? selection.Select(Resolve) : base.GetInputChildren();
        }

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            foreach (UiElement child in GetChildren(Widget.Embeddeds).Concat(GetChildren(Widget.Foreground)))
            {
                LayoutChild(child, constraints.Loosen());
                SetChildOffset(child, Vector2.Zero);
            }

            return constraints.Constrain(Vector2.Zero);
        }

        private UiElement Resolve(Widget child) => child is null ? null!
            : Children.FirstOrDefault(element => ReferenceEquals(element.Widget, child)) ?? child.CreateInstance();
    }
}
