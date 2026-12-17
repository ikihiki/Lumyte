using Lumyte.UI.Automation;
using Xunit;
using static Lumyte.UI.Application.Compose;
using static Lumyte.UI.TextEditing.Compose;

namespace Lumyte.UI.Application.Tests;

/// <summary>Exercises automatic connection ownership using a deterministic backend, without claiming physical IME support.</summary>
public sealed partial class TextHostTests
{
    /// <summary>Checks a hosted focus switch drains the old session before beginning another and connects controlled string updates.</summary>
    /// <returns>The verification.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task HostedEditorsShareOneBackendAndDrainBeforeSwitchingAsync()
    {
        var backend = new Backend();
        var provider = new LayoutProvider();
        UiApplicationWindowContext? main = null;
        UiApplicationWindowContext? child = null;
        string value = "initial";
        UiApplicationBuilder builder = UiApplication.CreateBuilder().Configure(new() { FrameInterval = TimeSpan.FromMilliseconds(1) });
        builder.UseDriver(() => new Driver(backend));
        builder.UseTextInput(_ => provider);
        builder.UseWindows(_ =>
        {
            UiWindowDeclaration primary = Window(
                "main",
                "Main",
                root: context =>
                {
                    main = context;
                    return Lumyte.UI.TextEditing.UiEditorTextContext.Provide(provider, TextBox(text: "first", width: 120, height: 24, testId: "first"));
                });
            UiWindowDeclaration additional = Window(
                "child",
                "Child",
                root: context =>
                {
                    child = context;
                    return Lumyte.UI.TextEditing.UiEditorTextContext.Provide(provider, TextBox(text: value, width: 120, height: 24, testId: "second", onTextChanged: change => value = change.Text));
                },
                initialClientSize: new(220, 100));
            return [primary, additional];
        });
        UiApplication app = builder.Build();
        Task running = app.RunAsync();
        await WaitAsync(app, () => app.State == UiApplicationState.Running);
        await app.Dispatcher.InvokeAsync(() =>
        {
            main!.Windows.SetKeyboardTarget(main.Window);
            Assert.True(main.View.CurrentSurface!.TryFocus(main.View.CurrentSurface.RootElement));
        });
        await WaitAsync(app, () => backend.Begins == 1);
        Session old = await app.Dispatcher.InvokeAsync(() => backend.Current!);
        await app.Dispatcher.InvokeAsync(() =>
        {
            old.DelayRelease = true;
            child!.Windows.SetKeyboardTarget(child.Window);
            Assert.True(child.View.CurrentSurface!.TryFocus(child.View.CurrentSurface.RootElement));
        });
        await child!.Automation.NextFrameAsync();
        await child.Automation.NextFrameAsync();
        await app.Dispatcher.InvokeAsync(() =>
        {
            Assert.Equal(1, backend.Begins);
            Assert.False(old.IsReleased);
            old.DelayRelease = false;
        });
        await WaitAsync(app, () => backend.Begins == 2);
        Assert.True(old.IsReleased);
        await new UiAutomationPage(child.Automation).GetByTestId("second").FillAsync("changed");
        Assert.Equal("changed", value);
        await app.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        await running;
        Assert.Equal(0, backend.Gates);
        Assert.True(backend.Current!.IsReleased);
        await app.DisposeAsync();
    }
}
