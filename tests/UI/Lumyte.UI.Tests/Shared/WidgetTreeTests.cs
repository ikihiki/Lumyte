using static Lumyte.UI.Compose;

namespace Lumyte.UI.Tests;

/// <summary>Tests fixed content construction, ownership and one-time initialization through generated APIs.</summary>
public sealed partial class WidgetTreeTests
{
    private sealed class CustomPanel : Definitions.Panel
    {
    }

    private sealed class DecoratedPanel : Definitions.Panel
    {
        public DecoratedPanel()
        {
            Foreground = CreateChildren(1);
            Embeddeds = CreateChildren();
        }

        public WidgetChildren Foreground { get; }

        public WidgetChildren Embeddeds { get; }
    }
}
