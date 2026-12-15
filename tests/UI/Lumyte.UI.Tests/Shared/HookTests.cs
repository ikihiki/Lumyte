using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Tests;

/// <summary>Exercises common function state and subtree context without a page host.</summary>
public sealed partial class HookTests
{
    private static Widget Body(UiElement element)
    {
        while (element is UiFunctionElement function)
        {
            element = function.Content;
        }

        return element.Widget;
    }
}
