using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Tests;

/// <summary>Checks custom runtime child indexes and proposed configuration validation.</summary>
public sealed partial class WidgetReplacementContractTests
{
    private sealed class CachedParent : Definitions.Panel
    {
        internal CachedParent(Widget child)
        {
            Children.Initialize(child);
        }

        internal bool Reject { get; init; }

        internal int ValidatedNodes { get; private set; }

        internal Widget? ValidatedParent { get; private set; }

        protected override UiElement CreateElement() => new CachedElement(this);

        protected override void ValidateDeclaration(UiWidgetValidationContext context)
        {
            ValidatedNodes = context.Nodes.Count;
            ValidatedParent = context.GetParent(Children[0]);
        }
    }

    private sealed class CachedElement(CachedParent widget) : UiElement<CachedParent>(widget)
    {
        internal UiElement? Selected { get; private set; }

        protected override Action PrepareUpdate(CachedParent next, UiElementUpdateContext context)
        {
            if (next.Reject)
            {
                throw new InvalidOperationException("Rejected exchange.");
            }

            UiElement selected = context.GetChildren(next.Children)[0];
            return () => Selected = selected;
        }
    }
}
