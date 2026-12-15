using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Application.Navigation.Tests;

/// <summary>Checks route registration is passive, atomic and frozen with application services.</summary>
public sealed partial class RegistrationTests
{
    private sealed class EmptyPage : IUiPage
    {
        public Widget Build(UiPageContext context) => Panel();
    }
}
