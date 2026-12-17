using Xunit;

namespace Lumyte.UI.Tests;

/// <summary>Exercises generated construction functions with real tree, layout, input and signal lifetimes.</summary>
public sealed partial class FunctionWidgetTests
{
    private static Lumyte.UI.Controls.Compose.Definitions.Button Body(UiElement element)
    {
        while (element is UiFunctionElement function)
        {
            element = function.Content;
        }

        return Assert.IsType<Lumyte.UI.Controls.Compose.Definitions.Button>(element.Widget);
    }
}
