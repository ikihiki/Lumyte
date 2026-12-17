using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Tests;

/// <summary>Exercises common function state and subtree context without a page host.</summary>
public sealed partial class HookTests
{
    /// <summary>Checks separately built roots cannot borrow another thread's provider.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task IndependentRootsRemainIsolatedAsync()
    {
        var context = new UiContextKey<string>();
        await Task.WhenAll(Enumerable.Range(0, 8).Select(index => Task.Run(() =>
        {
            string expected = index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            using var surface = new UiSurface(Provide(context, expected, HookTestUi.Reader(context)));
            Assert.Equal(expected, Body(surface.RootElement).AutomationName);
            Assert.Throws<InvalidOperationException>(() => UseContext(context));
        })));
    }
}
