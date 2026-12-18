using Lumyte.Diagnostics.UI.Automation.Client;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Xunit;

namespace Lumyte.UI.TextEditing.Tests;

/// <summary>Checks input execution over a fake HTTP handler, with no Vulkan or encoder.</summary>
public sealed partial class ConnectionTests
{
    /// <summary>Checks real text replacement and physical editing keys through the actual diagnostic wire and input connection.</summary>
    /// <returns>The asynchronous check.</returns>
    [Fact]
    public async Task DiagnosticExecutionReportsRealTextAndKeyboardWithoutValuesAsync()
    {
        using var handler = new EditingExecutionHandler();
        using var http = new HttpClient(handler) { BaseAddress = new("http://diagnostics/") };
        await using var client = new UiAutomationDiagnosticsClient(http, await handler.Ready);
        UiRemoteTarget target = Assert.Single(await client.ListTargetsAsync());
        await using UiRemoteControl control = await client.AcquireControlAsync(target.Id);
        UiRemoteLocator editor = control.Page.GetByTestId("editor").WithVideoLabel("入力欄");
        const string Secret = "private-not-for-video-abc";
        await editor.FillAsync(Secret);
        await control.Page.Expect(editor).ToHaveValueAsync(Secret);
        await editor.PressAsync("Backspace");
        await control.Page.Expect(editor).ToHaveValueAsync(Secret[..^1]);
        await editor.PressAsync("A", ["Control"]);
        await editor.PressAsync("Delete");
        await control.Page.Expect(editor).ToHaveValueAsync(string.Empty);
        await editor.FillAsync("日本語とemoji🙂");
        await control.Page.Expect(editor).ToHaveValueAsync("日本語とemoji🙂");
        await editor.PressAsync("Enter");
        await control.Page.Expect(editor).ToHaveValueAsync("日本語とemoji🙂");
        UiRemoteJob key = await control.StartAsync(new(2, "press", [new("test-id", Value: "editor")], Key: "Tab", Modifiers: []));
        Assert.Equal("Succeeded", (await key.WaitAsync()).State);
        UiRemoteExecutionInfo info = await key.GetExecutionAsync();
        Assert.Contains(info.Events, e => e.Kind == "key" && e.Key == "Tab" && e.Phase == "dispatched-down");
        await key.ReleaseAsync();
        string execution = string.Join("\n", handler.Execution);
        Assert.DoesNotContain(Secret, execution);
        Assert.DoesNotContain("日本語とemoji", execution);
        Assert.DoesNotContain("\"key\":\"A\"", execution);
        Assert.Contains("Backspace", execution);
        Assert.Contains("Delete", execution);
    }
}
