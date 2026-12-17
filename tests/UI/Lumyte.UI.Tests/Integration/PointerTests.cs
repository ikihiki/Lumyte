using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Tests;

/// <summary>Checks logical pointer routing, component-defined input traversal, capture and callback lifetime.</summary>
public sealed partial class PointerTests
{
    /// <summary>Checks dispatch preserves sequential cross-thread use and surface-local pointer identities.</summary>
    /// <returns>The asynchronous sequential input verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task DispatchHasNoCreatorThreadAffinityAndCapturesAreSurfaceLocalAsync()
    {
        int calls = 0;
        Lumyte.UI.Controls.Compose.Definitions.Button first = MakeButton(() => calls++);
        Lumyte.UI.Controls.Compose.Definitions.Button second = MakeButton(() => calls++);
        using UiSurface firstSurface = Surface(Panel()[first]);
        using UiSurface secondSurface = Surface(Panel()[second]);
        Assert.True(await Task.Run(() => Send(firstSurface, UiPointerPhase.Down)));
        Assert.True(Send(secondSurface, UiPointerPhase.Down));
        Assert.True(await Task.Run(() => Send(firstSurface, UiPointerPhase.Up)));
        Assert.True(Pressed(second));
        Assert.True(Send(secondSurface, UiPointerPhase.Up));
        Assert.Equal(2, calls);
    }
}
