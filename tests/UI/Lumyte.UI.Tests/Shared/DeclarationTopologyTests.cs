using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Tests;

/// <summary>Checks stable keys, computed arrays and instance-local topology.</summary>
public sealed partial class DeclarationTopologyTests
{
    private sealed class ParentObserver(Action<Widget?> observe) : CoreCompose.Definitions.Panel
    {
        protected override void ValidateDeclaration(UiWidgetValidationContext context) => observe(context.GetParent(this));
    }

    private sealed class VariableSlots : Lumyte.UI.Widget
    {
        public VariableSlots(int count, bool withContent)
        {
            for (int index = 0; index < count; index++)
            {
                WidgetChildren slot = CreateChildren();
                if (withContent && index == count - 1)
                {
                    slot.Initialize(Panel());
                }
            }
        }
    }
}
