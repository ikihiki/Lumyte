using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Tests;

/// <summary>Checks compatible leaf updates retain coherent validation and publication.</summary>
public sealed partial class LeafBatchTests
{
    private sealed class InspectingPanel(Action<float?[]> observe) : Definitions.Panel
    {
        protected override void ValidateDeclaration(UiWidgetValidationContext context) => observe(context.Nodes.OfType<Leaf>().Select(widget => widget.Width).ToArray());
    }

    private sealed class Leaf : Widget
    {
        private readonly UiArgument<float?> _width;

        internal Leaf(UiArgument<float?> width, bool reject = false)
        {
            _width = width;
            Reject = reject;
            Width = width.GetInitialValue();
            width.AttachTo(this, nameof(Width), Width, static (widget, value) => widget.Width = value);
        }

        internal bool Reject { get; }

        protected override UiElement CreateElement() => new LeafElement(this);

        protected override Widget RebuildDeclaration(UiWidgetRebuildContext context) => new Leaf(_width, Reject);
    }

    private sealed class LeafElement(Leaf widget) : UiElement<Leaf>(widget)
    {
        protected override Action? PrepareUpdate(Leaf next, UiElementUpdateContext context)
        {
            if (next.Reject && next.Width == 20)
            {
                throw new InvalidOperationException("Rejected candidate.");
            }

            return null;
        }
    }
}
