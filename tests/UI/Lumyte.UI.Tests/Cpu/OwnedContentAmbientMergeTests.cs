using Lumyte.Core.Time;
using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Tests;

/// <summary>Checks host ambient context survives component-owned refresh and projected viewport adoption.</summary>
public sealed partial class OwnedContentAmbientMergeTests
{
    /// <summary>Owned roots retain the host provider, respect nearer providers, and discard removed overrides.</summary>
    /// <param name="viewport">Whether refresh uses the unpublished viewport proposal path.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OwnedRefreshKeepsHostAmbientAndNearestProvider(bool viewport)
    {
        var key = new UiContextKey<string>();
        var environment = UiUseEnvironment.Provide(null, key, "window");
        using var surface = new UiSurface(new Host(key, viewport), new Dispatcher(), new SystemMonotonicClock(), environment);
        surface.SetViewport(new(100));
        surface.UpdateLayout();
        AssertValue("window");
        Refresh();
        AssertValue("window");
        surface.Rebuild(Provide(key, "nearer", new Host(key, viewport)));
        surface.UpdateLayout();
        AssertValue("nearer");
        Refresh();
        AssertValue("nearer");
        surface.Rebuild(new Host(key, viewport));
        surface.UpdateLayout();
        AssertValue("window");
        Refresh();
        AssertValue("window");

        void Refresh()
        {
            Assert.IsType<HostElement>(surface.RootElement).Request();
            surface.UpdateTree();
            surface.UpdateLayout();
        }

        void AssertValue(string expected)
        {
            HostElement owner = Assert.IsType<HostElement>(surface.RootElement);
            Assert.Equal(expected, owner.AcceptedValue);
            Assert.Same(surface, owner.PreparedSurface);
            UiFunctionElement reader = Assert.IsAssignableFrom<UiFunctionElement>(Assert.Single(owner.Children));
            Assert.Equal(expected, reader.Content.Widget.AutomationName);
        }
    }
}
