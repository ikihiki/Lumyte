using Lumyte.Input.Abstractions;
using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Tests;

/// <summary>Checks generic focus and key routing, traversal, ownership and component activation.</summary>
public sealed partial class KeyboardTests
{
    /// <summary>Checks focus and keys remain surface-local and permit sequential worker delivery.</summary>
    /// <returns>The sequential cross-thread verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task FocusAndKeysAreSurfaceLocalWithoutThreadAffinityAsync()
    {
        Lumyte.UI.Controls.Compose.Definitions.Button first = MakeButton();
        Lumyte.UI.Controls.Compose.Definitions.Button second = MakeButton();
        using UiSurface a = Surface(first);
        using UiSurface b = Surface(second);
        await Task.Run(() => Tab(a));
        Assert.Same(first, a.FocusedElement?.Widget);
        Assert.Null(b.FocusedElement?.Widget);
        Tab(b);
        Assert.True(await Task.Run(() => KeyDown(a, Key.Enter)));
        Assert.False(Pressed(second));
        Assert.True(KeyUp(a, Key.Enter));
    }
}
