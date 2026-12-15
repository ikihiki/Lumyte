using Xunit;
using static Lumyte.UI.Tests.FunctionTestUi;

namespace Lumyte.UI.Tests;

/// <summary>Exercises generated construction functions with real tree, layout, input and signal lifetimes.</summary>
public sealed partial class FunctionWidgetTests
{
    /// <summary>Checks sequential thread moves preserve state without requiring callers to enter a build context.</summary>
    /// <returns>The asynchronous test operation.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task SequentialThreadMovesPreserveStateAsync()
    {
        using var surface = new UiSurface(Counter("before"));
        Body(surface.RootElement).OnClick!();
        surface.UpdateTree();
        await Task.Run(() => surface.Rebuild(Counter("after")));
        await Task.Run(surface.UpdateTree);
        Assert.Equal("after:3", Body(surface.RootElement).AutomationName);
    }
}
