using static Lumyte.UI.Compose;

namespace Lumyte.UI.Tests;

/// <summary>Checks the shared partial-publication foundation before automatic signal subscriptions are introduced.</summary>
public sealed partial class ElementSubtreeTests
{
    private sealed class ChoicePanel : Definitions.Panel
    {
        protected override UiElement CreateElement() => new ChoiceElement(this);
    }

    private sealed class ChoiceElement(ChoicePanel widget) : UiElement<ChoicePanel>(widget)
    {
        internal UiElement? Selected { get; private set; }

        internal int Prepared { get; private set; }

        protected override Action PrepareUpdate(ChoicePanel next, UiElementUpdateContext context)
        {
            UiElement? selected = context.GetChildren(next.Children).FirstOrDefault();
            return () =>
            {
                Prepared++;
                Selected = selected;
            };
        }
    }

    private sealed class UniquePanel : Definitions.Panel
    {
        protected override void ValidateDeclaration(UiWidgetValidationContext context)
        {
            if (context.Nodes.Count(node => node.Key == "unique") > 1)
            {
                throw new ArgumentException("Duplicate projected identity.");
            }
        }
    }
}
