using Xunit;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Tests;

/// <summary>Checks passive declarations and independent mounted lifetimes.</summary>
public sealed partial class UiSurfaceTests
{
    /// <summary>Checks sequential operations on another thread need no explicit runtime or dispatcher.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task TreesCanBeUpdatedAcrossThreadsSequentiallyAsync()
    {
        using var surface = new UiSurface(Panel());
        UiElement element = surface.RootElement;
        await Task.Run(() =>
        {
            surface.Rebuild(Panel()[Button()]);
            surface.UpdateTree();
        });
        Assert.Same(element, surface.RootElement);
        Assert.Single(element.Children);
        await Task.Run(surface.Dispose);
        Assert.False(element.IsMounted);
    }
}
