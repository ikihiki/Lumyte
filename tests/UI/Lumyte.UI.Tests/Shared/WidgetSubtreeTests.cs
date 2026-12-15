using System.Numerics;
using Xunit;
using static Lumyte.UI.Compose;
using PanelWidget = Lumyte.UI.Compose.Definitions.Panel;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Tests;

/// <summary>Checks local reactive proposals preserve element state and validate coherent batches.</summary>
public sealed partial class WidgetSubtreeTests
{
    private sealed class ManualPanel : PanelWidget
    {
        private readonly UiArgument<float?> _width;

        internal ManualPanel(UiArgument<float?> width, Widget? child = null)
        {
            _width = width;
            Width = width.GetInitialValue();
            width.AttachTo(this, nameof(Width), Width, static (widget, value) => widget.Width = value);
            if (child is not null)
            {
                Children.Initialize(child);
            }
        }

        internal bool RejectExchange { get; init; }

        internal WidgetChildren? RetainFrom { get; init; }

        internal bool AddChildOnRebuild { get; init; }

        protected override UiElement CreateElement() => new ManualPanelElement(this);

        protected override Widget RebuildDeclaration(UiWidgetRebuildContext context)
        {
            var next = new ManualPanel(_width) { RejectExchange = RejectExchange, AddChildOnRebuild = AddChildOnRebuild, RetainFrom = RetainFrom };
            context.RetainChildren(RetainFrom ?? Children, next.Children);
            if (AddChildOnRebuild && Children.Count == 0)
            {
                next.Children.Initialize(Rectangle(width: 12, height: 10));
            }

            return next;
        }
    }

    private sealed class ManualPanelElement : UiElement<ManualPanel>
    {
        internal ManualPanelElement(ManualPanel widget)
            : base(widget)
        {
        }

        internal UiElement? Cached { get; private set; }

        internal object State { get; } = new();

        internal int ChildCommits { get; private set; }

        protected override Action? PrepareUpdate(ManualPanel next, UiElementUpdateContext context)
        {
            UiElement? child = context.GetChildren(next.Children).SingleOrDefault();
            if (ReferenceEquals(Cached, child))
            {
                return null;
            }

            if (IsMounted && next.RejectExchange)
            {
                throw new InvalidOperationException("Rejected replacement.");
            }

            return () =>
            {
                Cached = child;
                ChildCommits++;
            };
        }

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints)
        {
            Vector2 size = Cached is null ? Vector2.Zero : LayoutChild(Cached, constraints.Loosen());
            if (Cached is not null)
            {
                SetChildOffset(Cached, Vector2.Zero);
            }

            return constraints.Constrain(size);
        }
    }

    private sealed class ValidatingPanel : PanelWidget
    {
        internal string? ProposedKey { get; private set; }

        protected override void ValidateDeclaration(UiWidgetValidationContext context)
        {
            ProposedKey = Assert.Single(context.GetChildren(this)).Key;
            if (!context.Nodes.Any(node => node.Key == "anchor"))
            {
                throw new ArgumentException("An anchor is required.");
            }
        }
    }
}
