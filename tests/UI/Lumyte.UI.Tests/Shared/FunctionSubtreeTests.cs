using Xunit;

namespace Lumyte.UI.Tests;

/// <summary>Checks independent function subscriptions and atomic subtree publication.</summary>
public sealed partial class FunctionSubtreeTests
{
    private static Lumyte.UI.Compose.Definitions.Button Body(UiElement element) =>
        Assert.IsType<Lumyte.UI.Compose.Definitions.Button>(Assert.IsAssignableFrom<UiFunctionElement>(element).Content.Widget);

    private sealed class GlobalValidator : Lumyte.UI.Compose.Definitions.Panel
    {
        internal Action? Validated { get; init; }

        protected override void ValidateDeclaration(UiWidgetValidationContext context)
        {
            _ = context.Nodes;
            Validated?.Invoke();
        }
    }
}
