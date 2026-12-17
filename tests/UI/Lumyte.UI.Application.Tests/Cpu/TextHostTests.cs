using System.Numerics;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.TextEditing;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Automation;
using Lumyte.UI.TextEditing.Parley;
using Lumyte.UI.Windowing;
using Xunit;
using static Lumyte.UI.Application.Compose;
using static Lumyte.UI.TextEditing.Compose;

namespace Lumyte.UI.Application.Tests;

/// <summary>Exercises automatic connection ownership using a deterministic backend, without claiming physical IME support.</summary>
public sealed partial class TextHostTests
{
    /// <summary>Checks cached validation is invalidated when an initially empty descendant acquires an editor.</summary>
    /// <returns>The verification.</returns>
    [Fact]
    public async Task EditorValidationSeesLateChildInitializationAsync()
    {
        Lumyte.UI.CoreCompose.Definitions.Panel child = Lumyte.UI.CoreCompose.Panel();
        Lumyte.UI.CoreCompose.Definitions.Panel root = Lumyte.UI.CoreCompose.Panel()[child];
        await using UiApplication app = UiApplication.CreateBuilder().UseHeadless().UseRoot(_ => root).Build();
        app.ValidateEditors(root);
        child.Children.Initialize(new Lumyte.UI.TextEditing.Compose.Definitions.TextBox());
        Assert.Throws<UiApplicationException>(() => app.ValidateEditors(root));
    }

    /// <summary>Checks validation observes a newly mounted editor inside a locally replaced child without a new root declaration.</summary>
    /// <returns>The verification.</returns>
    [Fact]
    public async Task EditorValidationTracksPartialElementPublicationAsync()
    {
        var show = Signal.Create(false);
        Lumyte.UI.CoreCompose.Definitions.Panel root = Lumyte.UI.CoreCompose.Panel()[new SignalChildren(show)];
        using var surface = new UiSurface(root);
        surface.SetViewport(new(100, 100));
        surface.UpdateLayout();
        await using UiApplication app = UiApplication.CreateBuilder().UseHeadless().UseRoot(_ => root).Build();
        app.ValidateEditors(surface);
        show.Value = true;
        surface.UpdateLayout();
        Assert.Same(root, surface.Root);
        UiApplicationException error = Assert.Throws<UiApplicationException>(() => app.ValidateEditors(surface));
        Assert.Equal("invalid-editor", error.Code);
        show.Value = false;
        surface.UpdateLayout();
        Assert.Empty(surface.RootElement.Children[0].Children);
        app.ValidateEditors(surface);
    }

    /// <summary>Checks unrelated paint updates skip editor traversal but editing requirements still invalidate the cache.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Fact]
    public async Task EditorValidationUsesServiceRequirementsInsteadOfEveryTreePublicationAsync()
    {
        var color = Signal.Create(new SRgba<float>(1, 0, 0, 1));
        var readOnly = Signal.Create(true);
        var provider = new LayoutProvider();
        using var surface = new UiSurface(Lumyte.UI.CoreCompose.Panel()[
            Lumyte.UI.CoreCompose.Rectangle(fill: color), Lumyte.UI.TextEditing.UiEditorTextContext.Provide(provider, TextBox(text: "read only", isReadOnly: readOnly))]);
        await using UiApplication app = UiApplication.CreateBuilder().UseHeadless().UseRoot(_ => Lumyte.UI.CoreCompose.Panel()).Build();
        app.ValidateEditors(surface);
        ulong serviceRevision = surface.HostValidationRevision;
        ulong treeRevision = surface.TreeRevision;
        color.Value = new(0, 1, 0, 1);
        surface.UpdateTree();
        Assert.True(surface.TreeRevision > treeRevision);
        Assert.Equal(serviceRevision, surface.HostValidationRevision);
        app.ValidateEditors(surface);
        Assert.Equal(serviceRevision, surface.HostValidationRevision);
        readOnly.Value = false;
        surface.UpdateTree();
        Assert.True(surface.HostValidationRevision > serviceRevision);
        Assert.Equal("text-input-unavailable", Assert.Throws<UiApplicationException>(() => app.ValidateEditors(surface)).Code);
        readOnly.Value = true;
        surface.UpdateTree();
        app.ValidateEditors(surface);
        UiElement editor = surface.RootElement.Children[1];
        surface.Rebuild(Lumyte.UI.CoreCompose.Panel()[Lumyte.UI.CoreCompose.Rectangle(), new Lumyte.UI.TextEditing.Compose.Definitions.TextBox { Text = "read only", IsReadOnly = true }]);
        surface.UpdateTree();
        Assert.Same(editor, surface.RootElement.Children[1]);
        Assert.Equal("invalid-editor", Assert.Throws<UiApplicationException>(() => app.ValidateEditors(surface)).Code);
    }

    /// <summary>Automatic dialog text attachment guards nested dialogs and menus until backend retirement.</summary>
    /// <param name="menu">Selects a menu rather than a nested dialog.</param>
    /// <param name="candidates">Includes a visible candidate binding with delayed retirement.</param>
    /// <returns>The real application-loop verification.</returns>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task DialogEditorRetirementBlocksNestedAdmissionAsync(bool menu, bool candidates)
    {
        var backend = new Backend { CandidatesEnabled = candidates };
        using var engine = new ParleyTextEngine2D();
        using FileStream font = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf"));
        var provider = new ParleyUiTextLayoutProvider(engine, new() { FontFamily = engine.AddFont(font) });
        var open = Signal.Create(false);
        int factories = 0;
        int opened = 0;
        UiApplicationWindowContext? main = null;
        UiApplicationBuilder builder = UiApplication.CreateBuilder().Configure(new() { FrameInterval = TimeSpan.FromMilliseconds(1), ImeCandidates = new() { Policy = candidates ? ImeCandidateUiPolicy.PreferCustom : ImeCandidateUiPolicy.System } });
        builder.UseDriver(() => new Driver(backend));
        builder.UseTextInput(_ => provider);
        builder.UseWindows(_ => [Window("main", "Main", root: context =>
        {
            main = context;
            Lumyte.UI.Controls.Compose.Definitions.Button nestedContent = Lumyte.UI.CoreCompose.Compute(() =>
            {
                factories++;
                return Lumyte.UI.Controls.Compose.Button(width: 40, height: 20);
            });
            Lumyte.UI.Widget nested = menu
                ? Lumyte.UI.CoreCompose.Compute(() => Lumyte.UI.Windowing.Compose.Popup(key: "popup", anchor: "editor", isOpen: open.Value, onOpened: _ => opened++)[nestedContent])
                : Lumyte.UI.CoreCompose.Compute(() => Lumyte.UI.Windowing.Compose.Dialog(key: "inner", isOpen: open.Value, title: "Inner", onOpened: _ => opened++)[nestedContent]);
            return Lumyte.UI.Windowing.Compose.Dialog(key: "outer", title: "Outer", isOpen: true, initialFocus: "editor")[
                Lumyte.UI.CoreCompose.Stack()[Lumyte.UI.TextEditing.UiEditorTextContext.Provide(provider, TextBox(key: "editor", testId: "editor", text: "outer", width: 120, height: 24)), Lumyte.UI.Controls.Compose.Button(testId: "activate", width: 40, height: 20), nested]];
        })]);
        UiApplication app = builder.Build();
        Task running = app.RunAsync();
        Session? old = null;
        try
        {
            await WaitAsync(app, () => backend.Begins == 1 && main!.CaptureDialogs().Count == 1
                && (!candidates || app.Windows.CaptureWindows().Any(window => window.Role == UiWindowRole.ImeCandidates && window.IsVisible)));
            await app.Dispatcher.InvokeAsync(() =>
            {
                old = backend.Current!;
                old.DelayRelease = true;
                using (TextDocumentTransaction edit = old.Document.BeginEdit(TextEditOrigin.Platform))
                {
                    edit.SetComposition(new(Guid.NewGuid(), new(0, 1), []));
                    edit.Commit();
                }

                Assert.True(old.Status.IsComposing);
                factories = 0;
                open.Value = true;
            });
            for (int index = 0; index < 8; index++)
            {
                await main!.Automation.NextFrameAsync();
            }

            await app.Dispatcher.InvokeAsync(() =>
            {
                Assert.False(old!.IsReleased);
                Assert.True(old.Status.IsComposing);
                Assert.Equal(menu ? 1 : 0, factories);
                Assert.Equal(0, opened);
                UiDialogOpened outer = Assert.Single(main!.CaptureDialogs());
                if (!menu)
                {
                    UiWindowSnapshot inner = Assert.Single(app.Windows.CaptureWindows(), window => window.Owner == outer.Window && window.Role == UiWindowRole.Normal);
                    Assert.False(inner.ShowIssued);
                    Assert.False(inner.IsVisible);
                }

                old.DelayRelease = false;
            });
            if (candidates)
            {
                await WaitAsync(app, () => backend.CandidateRetirementStarted);
                for (int index = 0; index < 8; index++)
                {
                    await main!.Automation.NextFrameAsync();
                }

                await app.Dispatcher.InvokeAsync(() =>
                {
                    Assert.True(old!.IsReleased);
                    Assert.Equal(menu ? 1 : 0, factories);
                    Assert.Equal(0, opened);
                    UiDialogOpened outer = Assert.Single(main!.CaptureDialogs());
                    if (!menu)
                    {
                        UiWindowSnapshot inner = Assert.Single(app.Windows.CaptureWindows(), window => window.Owner == outer.Window && window.Role == UiWindowRole.Normal);
                        Assert.False(inner.ShowIssued);
                        Assert.False(inner.IsVisible);
                    }

                    backend.CandidateRetirement.TrySetResult();
                });
            }

            await WaitAsync(app, () => opened == 1);
            Assert.True(old!.IsReleased);
            Assert.Equal(1, factories);
            await app.Dispatcher.InvokeAsync(() => open.Value = false);
            await WaitAsync(app, () => main!.CaptureDialogs().Count == 1
                && app.Windows.CaptureWindows().Count(window => window.Role == UiWindowRole.Normal) == 2);
            IUiAutomationHost outerHost = await app.Dispatcher.InvokeAsync(() => main!.GetDialogAutomation(Assert.Single(main.CaptureDialogs()).DialogId));
            if (!menu)
            {
                await app.Dispatcher.InvokeAsync(() => Assert.Equal(Assert.Single(main!.CaptureDialogs()).Window, app.Windows.GetKeyboardTarget(main.Window)));
                await using IUiAutomationInputLease keys = await outerHost.AcquireInputAsync();
                await outerHost.RunOnUiThreadAsync(surface =>
                {
                    Assert.True(keys.Dispatch(surface, new UiKeyInput(Lumyte.Input.Abstractions.Key.Tab, true)));
                    keys.Dispatch(surface, new UiKeyInput(Lumyte.Input.Abstractions.Key.Tab, false));
                    Assert.Equal("activate", surface.FocusedElement!.Widget.TestId);
                    return true;
                });
            }

            var page = new UiAutomationPage(outerHost);
            await page.GetByTestId("activate").ClickAsync();
            await page.GetByTestId("editor").FillAsync("resumed");
            await WaitAsync(app, () => backend.Begins >= 2);
            await app.Dispatcher.InvokeAsync(() =>
            {
                Assert.False(backend.Current!.IsReleased);
                Assert.Equal("resumed", backend.Current.Document.CaptureSnapshot().CommittedText);
            });
        }
        finally
        {
            if (old is not null)
            {
                await app.Dispatcher.InvokeAsync(() =>
                {
                    old.DelayRelease = false;
                    backend.CandidateRetirement.TrySetResult();
                });
            }

            await app.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
            await running;
            await app.DisposeAsync();
        }

        Assert.Equal(0, backend.Gates);
    }

    /// <summary>Modeless opening drains old text and candidate presentations, then permits owner editing before close.</summary>
    /// <param name="candidates">Whether the real candidate binding has delayed retirement.</param>
    /// <returns>The application-loop check.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ModelessOwnerEditingResumesBeforeDialogCloseAsync(bool candidates)
    {
        var backend = new Backend { CandidatesEnabled = candidates };
        using var engine = new ParleyTextEngine2D();
        using FileStream font = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf"));
        var provider = new ParleyUiTextLayoutProvider(engine, new() { FontFamily = engine.AddFont(font) });
        var open = Signal.Create(false);
        var modal = Signal.Create(false);
        int opened = 0;
        UiApplicationWindowContext? main = null;
        UiApplicationBuilder builder = UiApplication.CreateBuilder().Configure(new() { FrameInterval = TimeSpan.FromMilliseconds(1), ImeCandidates = new() { Policy = candidates ? ImeCandidateUiPolicy.PreferCustom : ImeCandidateUiPolicy.System } });
        builder.UseDriver(() => new Driver(backend));
        builder.UseTextInput(_ => provider);
        builder.UseWindows(_ => [Window("main", "Main", root: context =>
        {
            main = context;
            return Lumyte.UI.CoreCompose.Stack()[
                Lumyte.UI.TextEditing.UiEditorTextContext.Provide(provider, TextBox(key: "editor", testId: "editor", text: "owner", width: 120, height: 24)),
                Lumyte.UI.Controls.Compose.Button(testId: "activate", width: 40, height: 20),
                Lumyte.UI.CoreCompose.Compute(() => Lumyte.UI.Windowing.Compose.Dialog(key: "dialog", isOpen: open.Value, isModal: modal.Value, initialClientSize: new Vector2(80, 60), onOpened: _ => opened++)[Lumyte.UI.Controls.Compose.Button()])];
        })]);
        UiApplication app = builder.Build();
        Task running = app.RunAsync();
        Session? old = null;
        try
        {
            await WaitAsync(app, () => main is not null);
            await new UiAutomationPage(main!.Automation).GetByTestId("activate").ClickAsync();
            await new UiAutomationPage(main.Automation).GetByTestId("editor").FillAsync("initial");
            await WaitAsync(app, () => backend.Current is not null && (!candidates || app.Windows.CaptureWindows().Any(window => window.Role == UiWindowRole.ImeCandidates && window.IsVisible)));
            await app.Dispatcher.InvokeAsync(() =>
            {
                old = backend.Current!;
                old.DelayRelease = true;
                using (TextDocumentTransaction edit = old.Document.BeginEdit(TextEditOrigin.Platform))
                {
                    edit.SetComposition(new(Guid.NewGuid(), new(0, 1), []));
                    edit.Commit();
                }

                Assert.True(old.Status.IsComposing);
                open.Value = true;
            });
            for (int index = 0; index < 8; index++)
            {
                await main.Automation.NextFrameAsync();
            }

            await app.Dispatcher.InvokeAsync(() =>
            {
                Assert.Equal(0, opened);
                Assert.False(old!.IsReleased);
                old.DelayRelease = false;
            });
            if (candidates)
            {
                await WaitAsync(app, () => backend.CandidateRetirementStarted);
                await app.Dispatcher.InvokeAsync(() =>
                {
                    Assert.Equal(0, opened);
                    backend.CandidateRetirement.TrySetResult();
                });
            }

            await WaitAsync(app, () => opened == 1);
            await new UiAutomationPage(main.Automation).GetByTestId("activate").ClickAsync();
            await new UiAutomationPage(main.Automation).GetByTestId("editor").FillAsync("modeless editing");
            await WaitAsync(app, () => backend.Current is { IsReleased: false } && !ReferenceEquals(old, backend.Current));
            await app.Dispatcher.InvokeAsync(() =>
            {
                Assert.Single(main.CaptureDialogs());
                Assert.Equal("modeless editing", backend.Current!.Document.CaptureSnapshot().CommittedText);
                Assert.Equal(main.Window, app.Windows.GetKeyboardTarget(main.Window));
                modal.Value = true;
            });
            await WaitAsync(app, () => opened == 2);
            await app.Dispatcher.InvokeAsync(() =>
            {
                Assert.True(backend.Current!.IsReleased);
                Assert.NotEqual(main.Window, app.Windows.GetKeyboardTarget(main.Window));
                modal.Value = false;
            });
            await WaitAsync(app, () => opened == 3);
            await new UiAutomationPage(main.Automation).GetByTestId("activate").ClickAsync();
            await new UiAutomationPage(main.Automation).GetByTestId("editor").FillAsync("resumed again");
            await WaitAsync(app, () => backend.Current is { IsReleased: false });
            await app.Dispatcher.InvokeAsync(() => Assert.Equal("resumed again", backend.Current!.Document.CaptureSnapshot().CommittedText));
        }
        finally
        {
            await app.Dispatcher.InvokeAsync(() =>
            {
                if (old is not null)
                {
                    old.DelayRelease = false;
                }

                backend.CandidateRetirement.TrySetResult();
            });
            await app.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
            await running;
            await app.DisposeAsync();
        }

        Assert.Equal(0, backend.Gates);
    }
}
