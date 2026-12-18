using System.Numerics;
using System.Reflection;
using Xunit;
using static Lumyte.UI.WebView.UiWebViewHooks;

namespace Lumyte.UI.WebView.Tests;

/// <summary>Checks declarative hooks against an in-memory session provider without CEF.</summary>
public sealed partial class UseWebViewTests
{
    /// <summary>Hooks reject callback/outside-function use and explain missing backend configuration.</summary>
    [Fact]
    public void FunctionAndProviderBoundariesAreExplicit()
    {
        Assert.Contains("composable function", Assert.Throws<InvalidOperationException>(() => UseWebView("help", new("https://example.invalid/"))).Message);
        var probe = new WebViewFunctionUi.Probe();
        Assert.Empty(probe.Sessions);
        Widget passive = WebViewFunctionUi.Root(probe);
        Assert.Empty(probe.Sessions);
        Assert.Contains("UseCefWebViews", Assert.Throws<InvalidOperationException>(() => new UiSurface(passive)).Message);
    }

    /// <summary>Standalone engine-free providers preserve borrowed sessions, layout, clipping and native input.</summary>
    [Fact]
    public void NestedFunctionComposesWithNativeUiAndRetainsBorrowedSession()
    {
        var probe = new WebViewFunctionUi.Probe();
        var provider = new Sessions();
        Widget Tree() => ProvideWebViewSessions(provider, WebViewFunctionUi.Root(probe));
        using var surface = new UiSurface(Tree());
        surface.SetViewport(new(220, 170));
        surface.UpdateLayout();
        UiWebViewSession session = Assert.Single(probe.Sessions);
        object token = Assert.Single(probe.Tokens);
        UiElement browser = Elements(surface.RootElement).Single(element => element.Widget.AutomationName == "help-browser");
        Assert.Equal(new Vector2(180, 110), browser.Size);
        Assert.True(Origin(browser).Y > 24);
        Assert.Contains(Elements(surface.RootElement), element => element.Widget is Lumyte.UI.Media.Compose.Definitions.Text);
        Assert.True(surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(5, 25))));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(5, 25)));
        Assert.Equal(1, probe.Clicks);
        Assert.False(surface.Dispatch(new UiPointerInput(2, UiPointerPhase.Down, new(5, 185))));
        Delegate[] subscribers = Subscribers(session);
        Assert.Single(subscribers);
        for (int index = 0; index < 3; index++)
        {
            surface.Rebuild(Tree());
            surface.UpdateLayout();
            probe.Revision.Value++;
            surface.UpdateLayout();
        }

        Assert.All(probe.Sessions, item => Assert.Same(session, item));
        Assert.All(probe.Tokens, item => Assert.Same(token, item));
        Assert.Equal(subscribers, Subscribers(session));
        Assert.Equal(1, provider.Created);
        Assert.Empty(provider.Commands);
        Assert.Null(typeof(UiWebViewSession).GetField("StateChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session));
        probe.Click!();
        Assert.Equal(2, probe.Clicks);
        Assert.Throws<InvalidOperationException>(() => new UiSurface(ProvideWebViewSessions(provider, WebViewFunctionUi.HelpPane(probe))));
        probe.ShowView = false;
        surface.Rebuild(Tree());
        surface.UpdateLayout();
        Assert.Empty(Subscribers(session));
        Assert.Equal(UiWebViewState.Creating, session.State);
        probe.ShowView = true;
        surface.Rebuild(Tree());
        surface.UpdateLayout();
        Assert.Same(session, probe.Sessions[^1]);
        Assert.Single(Subscribers(session));
    }

    /// <summary>Keys and initial addresses are validated on every build, including retained functions.</summary>
    /// <param name="key">The invalid key.</param>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void EmptyKeysAreRejected(string key)
    {
        var probe = new WebViewFunctionUi.Probe { SessionKey = key };
        Assert.Throws<ArgumentException>(() => new UiSurface(ProvideWebViewSessions(new Sessions(), WebViewFunctionUi.HelpPane(probe))));
    }

    /// <summary>A provider cannot turn unsupported addresses into implicit browser requests.</summary>
    /// <param name="address">The unsupported address.</param>
    [Theory]
    [InlineData("file:///private.html")]
    [InlineData("relative/path")]
    public void UnsupportedInitialAddressesAreRejected(string address)
    {
        var probe = new WebViewFunctionUi.Probe { InitialUri = new Uri(address, UriKind.RelativeOrAbsolute) };
        Assert.Throws<ArgumentException>(() => new UiSurface(ProvideWebViewSessions(new Sessions(), WebViewFunctionUi.HelpPane(probe))));
    }

    /// <summary>URI changes cannot silently renavigate an existing key.</summary>
    [Fact]
    public void ChangedInitialUriIsRejectedWithoutCommands()
    {
        var probe = new WebViewFunctionUi.Probe();
        var provider = new Sessions();
        using var surface = new UiSurface(ProvideWebViewSessions(provider, WebViewFunctionUi.HelpPane(probe)));
        probe.InitialUri = new("https://example.invalid/other");
        surface.Rebuild(ProvideWebViewSessions(provider, WebViewFunctionUi.HelpPane(probe)));
        Assert.Throws<ArgumentException>(surface.UpdateTree);
        Assert.Equal(1, provider.Created);
        Assert.Empty(provider.Commands);
    }

    /// <summary>Generated function message callbacks stay latest and exactly once through ownership transitions.</summary>
    [Fact]
    public void DeclarativeMessageCallbackTracksMountedWidget()
    {
        var probe = new WebViewFunctionUi.Probe();
        var provider = new Sessions();
        Widget Tree() => ProvideWebViewSessions(provider, WebViewFunctionUi.HelpPane(probe));
        using var surface = new UiSurface(Tree());
        surface.UpdateLayout();
        UiWebViewSession first = probe.Sessions[^1];
        first.Update(UiWebViewState.Ready);
        first.HostMessagesAvailable = true;
        for (int index = 0; index < 10; index++)
        {
            probe.Revision.Value = index;
            surface.Rebuild(Tree());
            surface.UpdateLayout();
            first.ReceiveMessage(new("https://example.invalid/"), "42");
            Assert.Equal(index + 1, probe.Messages);
            Assert.Equal(index, probe.LastMessageRevision);
            Assert.Equal("42", probe.LastMessage);
            surface.UpdateLayout();
        }

        probe.ShowView = false;
        surface.Rebuild(Tree());
        surface.UpdateLayout();
        first.ReceiveMessage(new("https://example.invalid/"), "42");
        Assert.Equal(10, probe.Messages);
        Assert.Equal(UiWebViewState.Ready, first.State);
        probe.ShowView = true;
        surface.Rebuild(Tree());
        surface.UpdateLayout();
        first.ReceiveMessage(new("https://example.invalid/"), "42");
        Assert.Equal(11, probe.Messages);
        probe.SessionKey = "second";
        surface.Rebuild(Tree());
        surface.UpdateLayout();
        UiWebViewSession second = probe.Sessions[^1];
        Assert.NotSame(first, second);
        second.Update(UiWebViewState.Ready);
        second.HostMessagesAvailable = true;
        first.ReceiveMessage(new("https://example.invalid/"), "42");
        Assert.Equal(11, probe.Messages);
        second.ReceiveMessage(new("https://example.invalid/"), "43");
        Assert.Equal(12, probe.Messages);
        surface.Dispose();
        second.ReceiveMessage(new("https://example.invalid/"), "44");
        Assert.Equal(12, probe.Messages);
        Assert.Equal(UiWebViewState.Ready, second.State);
    }
}
