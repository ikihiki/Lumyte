using System.Numerics;
using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Tests;

/// <summary>Tests one-way layout, generated parameters and transactional geometry publication.</summary>
public sealed partial class LayoutTests
{
    private static UiElement Find(UiSurface surface, Widget widget) =>
        UiSurface.CollectElements(surface.RootElement).Single(element => ReferenceEquals(element.Widget, widget));

    private sealed class EmptyLeaf : Widget
    {
    }

    private sealed class GroupedWidget : Widget
    {
        public GroupedWidget()
        {
            Embeddeds = CreateChildren();
            Foreground = CreateChildren();
        }

        public WidgetChildren Embeddeds { get; }

        public WidgetChildren Foreground { get; }

        public bool SkipEmbeddeds { get; set; }

        public GroupedElement Runtime { get; private set; } = null!;

        protected override UiElement CreateElement() => Runtime = new(this);
    }

    private sealed class GroupedElement(GroupedWidget widget) : UiElement<GroupedWidget>(widget)
    {
        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            foreach (UiElement child in GetChildren(Widget.Foreground).Concat(Widget.SkipEmbeddeds ? Array.Empty<UiElement>() : GetChildren(Widget.Embeddeds)))
            {
                LayoutChild(child, constraints.Loosen());
                SetChildOffset(child, Vector2.Zero);
            }

            return constraints.Constrain(Vector2.Zero);
        }
    }

    // These private test handles expose observations from the runtime under test; the product Widget has no instance getter.
    private sealed class Leaf(Vector2 preferredSize) : Widget
    {
        public Vector2 PreferredSize { get; } = preferredSize;

        public LeafElement Runtime { get; private set; } = null!;

        public int Calls => Runtime.Calls;

        public UiBoxConstraints LastConstraints => Runtime.LastConstraints;

        public Action? DuringLayout { get; set; }

        public Vector2? RawResult { get; set; }

        public void UpdatePreferredSize(Vector2 size) => Runtime.UpdatePreferredSize(size);

        protected override UiElement CreateElement() => Runtime = new(this);
    }

    private sealed class LeafElement(Leaf widget) : UiElement<Leaf>(widget)
    {
        private Vector2 _preferredSize = widget.PreferredSize;

        public int Calls { get; private set; }

        public UiBoxConstraints LastConstraints { get; private set; }

        public void UpdatePreferredSize(Vector2 size)
        {
            _preferredSize = size;
            InvalidateLayout();
        }

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            Calls++;
            LastConstraints = constraints;
            Widget.DuringLayout?.Invoke();
            return Widget.RawResult ?? constraints.Constrain(_preferredSize);
        }
    }

    private sealed class WrappingLeaf : Widget
    {
        public WrappingElement Runtime { get; private set; } = null!;

        public int Calls => Runtime.Calls;

        protected override UiElement CreateElement() => Runtime = new(this);
    }

    private sealed class WrappingElement(WrappingLeaf widget) : UiElement<WrappingLeaf>(widget)
    {
        public int Calls { get; private set; }

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            Calls++;
            float width = constraints.Constrain(new(100, 0)).X;
            float height = MathF.Ceiling(100 / width) * 10;
            return constraints.Constrain(new(width, height));
        }
    }

    private sealed class ProtocolPanel : Definitions.Panel
    {
        public Func<ProtocolElement, UiBoxConstraints, Vector2>? Compute { get; set; }

        public ProtocolElement? Runtime { get; private set; }

        public Vector2 RunChild(Widget child, UiBoxConstraints constraints) =>
            (Runtime ?? throw new InvalidOperationException("Not mounted.")).RunChild(child, constraints);

        protected override UiElement CreateElement() => Runtime = new(this);
    }

    private sealed class ProtocolElement(ProtocolPanel widget) : UiElement<ProtocolPanel>(widget)
    {
        public Vector2 RunChild(Widget child, UiBoxConstraints constraints) => LayoutChild(Resolve(child), constraints);

        public void OffsetChild(Widget child, Vector2 offset) => SetChildOffset(Resolve(child), offset);

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            if (Widget.Compute is { } compute)
            {
                return compute(this, constraints);
            }

            Vector2 size = Vector2.Zero;
            foreach (UiElement child in GetChildren(Widget.Children))
            {
                size = Vector2.Max(size, LayoutChild(child, constraints.Loosen()));
                SetChildOffset(child, Vector2.Zero);
            }

            return UiLayoutMath.FillBounded(constraints, size.X, size.Y);
        }

        private UiElement Resolve(Widget child)
        {
            ArgumentNullException.ThrowIfNull(child);
            return Children.FirstOrDefault(element => ReferenceEquals(element.Widget, child)) ?? child.CreateInstance();
        }
    }
}
