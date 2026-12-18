using System.Text.Json;
using Lumyte.Diagnostics.UI.Automation.Client;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Lumyte.UI;
using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.Diagnostics.UI.Automation.Tests;

/// <summary>Checks read-only media semantics through runtime mapping and the typed wire client.</summary>
public sealed partial class SemanticValueTests
{
    /// <summary>Remote wheel cannot mutate an occluding sibling instead of the requested subtree.</summary>
    /// <returns>The asynchronous check.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task RemoteScrollRejectsOccludingSiblingAsync()
    {
        using var requested = new ScrollController();
        using var covering = new ScrollController();
        using var handler = new LoopbackHandler(configureSurface: surface => surface.Rebuild(Panel()[ScrollView(controller: requested, testId: "requested", width: 200, height: 100)[SizedBox(height: 600)], ScrollView(controller: covering, width: 200, height: 100)[SizedBox(height: 600)]]));
        using var http = new HttpClient(handler) { BaseAddress = new("http://diagnostics/") };
        await using var client = new UiAutomationDiagnosticsClient(http, await handler.Ready);
        UiRemoteTarget target = Assert.Single(await client.ListTargetsAsync());
        await using UiRemoteControl control = await client.AcquireControlAsync(target.Id);
        await Assert.ThrowsAnyAsync<Exception>(() => control.Page.GetByTestId("requested").ScrollAsync(new(0, 50)));
        Assert.Equal(0, requested.Offset);
        Assert.Equal(0, covering.Offset);
    }

    /// <summary>Checks typed version-five wheel and legacy snapshot role projection through HTTP.</summary>
    /// <returns>The asynchronous check.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task ClientScrollUsesVersionFiveAndPreservesSnapshotShapeAsync()
    {
        using var controller = new ScrollController();
        using var handler = new LoopbackHandler(configureSurface: surface => surface.Rebuild(ScrollView(controller: controller, testId: "viewport")[Stack()[SizedBox(height: 600), new SemanticWidget { Role = UiRole.CheckBox, Checked = null, Selected = true, Group = new(surface.RootElement.AutomationId.SurfaceId, 42), Option = "a", Selection = "a" }]]));
        using var http = new HttpClient(handler) { BaseAddress = new("http://diagnostics/") };
        await using var client = new UiAutomationDiagnosticsClient(http, await handler.Ready);
        UiRemoteTarget target = Assert.Single(await client.ListTargetsAsync());
        await using UiRemoteControl control = await client.AcquireControlAsync(target.Id);
        await control.Page.GetByTestId("viewport").ScrollAsync(new(0, 50));
        UiRemoteJob job = await client.Page(target.Id).StartObservationAsync(new(4, "snapshot", []));
        UiRemoteJobStatus status = await job.WaitAsync();
        byte[] bytes = await job.DownloadArtifactAsync(status.ResultArtifactId!.Value);
        FrozenV4Snapshot snapshot = JsonSerializer.Deserialize(bytes, FrozenV4Context.Default.FrozenV4Snapshot)!;
        FrozenV4Node choice = snapshot.Nodes.Single(node => node.Role == "checkbox");
        Assert.Null(choice.IsChecked);
        Assert.True(choice.IsSelected);
        Assert.Equal("42", choice.SelectionGroup);
        Assert.Equal("a", choice.OptionKey);
        Assert.Equal("a", choice.SelectedKey);
        Assert.Equal(-50, snapshot.Nodes[1].Bounds.Y);
        Assert.Equal("none", snapshot.Nodes[0].Role);
        await job.ReleaseAsync();
    }

    /// <summary>Checks strict old readers see the original shape for real scroll nodes.</summary>
    /// <param name="version">The old schema version.</param>
    /// <returns>The asynchronous check.</returns>
    [Trait("Execution", "Integration")]
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ScrollViewportProjectsToStrictOldNodeShapeAsync(int version)
    {
        using var handler = new LoopbackHandler(configureSurface: surface => surface.Rebuild(ScrollView(testId: "viewport")[SizedBox(height: 600)]));
        using var http = new HttpClient(handler) { BaseAddress = new("http://diagnostics/") };
        await using var client = new UiAutomationDiagnosticsClient(http, await handler.Ready);
        UiRemoteTarget target = Assert.Single(await client.ListTargetsAsync());
        UiRemoteJob job = await client.Page(target.Id).StartObservationAsync(new(version, "snapshot", []));
        UiRemoteJobStatus status = await job.WaitAsync();
        byte[] bytes = await job.DownloadArtifactAsync(status.ResultArtifactId!.Value);
        OldSnapshot snapshot = JsonSerializer.Deserialize(bytes, OldWireContext.Default.OldSnapshot)!;
        Assert.Equal("none", snapshot.Nodes[0].Role);
        await job.ReleaseAsync();
    }

    /// <summary>Checks all new roles roundtrip, locate correctly, and retain semantic value/state.</summary>
    /// <returns>The asynchronous check.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task ClientCarriesReadOnlySemanticStateAsync()
    {
        using var handler = new LoopbackHandler(configureSurface: surface => surface.Rebuild(Panel()[
            new SemanticWidget { Role = UiRole.Text, Checked = null, Selected = true, Group = new(surface.RootElement.AutomationId.SurfaceId, ulong.MaxValue), Option = "日本語", Selection = "日本語" },
            new SemanticWidget { Role = UiRole.Image },
            new SemanticWidget { Role = UiRole.Icon },
            new SemanticWidget { Role = UiRole.ProgressBar, Value = 0.375 },
            new SemanticWidget { Role = UiRole.BusyIndicator, Indeterminate = true }]));
        using var http = new HttpClient(handler) { BaseAddress = new("http://diagnostics/") };
        await using var client = new UiAutomationDiagnosticsClient(http, await handler.Ready);
        UiRemoteTarget target = Assert.Single(await client.ListTargetsAsync());
        UiRemotePage page = client.Page(target.Id);
        foreach (string role in new[] { "text", "image", "icon", "progressbar", "busyindicator" })
        {
            Assert.Equal(1, await page.GetByRole(role).CountAsync());
        }

        Assert.Throws<ArgumentException>(() => page.GetByRole("progress-bar"));
        UiRemoteJob job = await page.StartObservationAsync(new(4, "snapshot", []));
        UiRemoteJobStatus status = await job.WaitAsync();
        Assert.Equal("Succeeded", status.State);
        byte[] bytes = await job.DownloadArtifactAsync(status.ResultArtifactId!.Value);
        using var raw = JsonDocument.Parse(bytes);
        Assert.Equal("18446744073709551615", raw.RootElement.GetProperty("nodes").EnumerateArray().Single(node => node.GetProperty("role").GetString() == "text").GetProperty("selectionGroup").GetString());
        Assert.Equal(JsonValueKind.Null, raw.RootElement.GetProperty("nodes").EnumerateArray().Single(node => node.GetProperty("role").GetString() == "text").GetProperty("isChecked").ValueKind);
        foreach (JsonElement node in raw.RootElement.GetProperty("nodes").EnumerateArray())
        {
            Assert.Equal(23, node.EnumerateObject().Count());
            Assert.True(node.TryGetProperty("isChecked", out _));
            Assert.True(node.TryGetProperty("isSelected", out _));
            Assert.True(node.TryGetProperty("selectionGroup", out _));
            Assert.True(node.TryGetProperty("optionKey", out _));
            Assert.True(node.TryGetProperty("selectedKey", out _));
        }

        UiRemoteSnapshot snapshot = JsonSerializer.Deserialize(bytes, UiAutomationJsonContext.Default.UiRemoteSnapshot)!;
        UiRemoteNode progress = snapshot.Nodes.Single(node => node.Role == "progressbar");
        Assert.Equal(0.375, progress.Value);
        Assert.False(progress.IsIndeterminate);
        UiRemoteNode busy = snapshot.Nodes.Single(node => node.Role == "busyindicator");
        Assert.Null(busy.Value);
        Assert.True(busy.IsIndeterminate);
        Assert.All(snapshot.Nodes, node => Assert.Empty(node.Actions));
        UiRemoteNode choice = snapshot.Nodes.Single(node => node.Role == "text");
        Assert.Null(choice.IsChecked);
        Assert.True(choice.IsSelected);
        Assert.Equal("18446744073709551615", choice.SelectionGroup);
        Assert.Equal("日本語", choice.OptionKey);
        Assert.Equal("日本語", choice.SelectedKey);
        Assert.Equal(0, handler.Clicks);
        await job.ReleaseAsync();
    }

    /// <summary>Checks desired actions never upgrade an observation page to input authority.</summary>
    /// <returns>The asynchronous check.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task SelectionRequiresAnExplicitControlPageAsync()
    {
        using var handler = new LoopbackHandler();
        using var http = new HttpClient(handler) { BaseAddress = new("http://diagnostics/") };
        await using var client = new UiAutomationDiagnosticsClient(http, await handler.Ready);
        UiRemotePage page = client.Page(Assert.Single(await client.ListTargetsAsync()).Id);
        Assert.Equal(0, await page.GetByRole("checkbox").CountAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => page.GetByTestId("save").CheckAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => page.GetByTestId("save").UncheckAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => page.GetByTestId("save").SelectOptionAsync("one"));
        Assert.Empty(handler.ActionBodies);
    }

    /// <summary>Old strict source-generated readers consume the original node shape only.</summary>
    /// <param name="version">The requested old schema.</param>
    /// <returns>The asynchronous check.</returns>
    [Trait("Execution", "Integration")]
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task LegacySnapshotPreservesOldWireShapeAsync(int version)
    {
        using var handler = new LoopbackHandler(configureSurface: surface => surface.Rebuild(Panel()[
            new SemanticWidget { Role = UiRole.CheckBox, Checked = true, Selected = true, Option = "a", Actions = UiAutomationActions.Check | UiAutomationActions.SelectOption }]));
        using var http = new HttpClient(handler) { BaseAddress = new("http://diagnostics/") };
        await using var client = new UiAutomationDiagnosticsClient(http, await handler.Ready);
        UiRemotePage page = client.Page(Assert.Single(await client.ListTargetsAsync()).Id);
        UiRemoteJob job = await page.StartObservationAsync(new(version, "snapshot", []));
        UiRemoteJobStatus status = await job.WaitAsync();
        Assert.Equal("Succeeded", status.State);
        byte[] bytes = await job.DownloadArtifactAsync(status.ResultArtifactId!.Value);
        OldSnapshot snapshot = JsonSerializer.Deserialize(bytes, OldWireContext.Default.OldSnapshot)!;
        byte[] oldRoundTrip = JsonSerializer.SerializeToUtf8Bytes(snapshot, OldWireContext.Default.OldSnapshot);
        Assert.Equal(snapshot.Nodes.Length, JsonSerializer.Deserialize(oldRoundTrip, OldWireContext.Default.OldSnapshot)!.Nodes.Length);
        Assert.All(snapshot.Nodes, node =>
        {
            Assert.DoesNotContain(node.Role, new[] { "checkbox", "togglebutton", "switch", "radiobutton", "radiogroup" });
            Assert.DoesNotContain("check", node.Actions);
            Assert.DoesNotContain("select-option", node.Actions);
        });
        using var raw = JsonDocument.Parse(bytes);
        foreach (JsonElement node in raw.RootElement.GetProperty("nodes").EnumerateArray())
        {
            Assert.Equal(18, node.EnumerateObject().Count());
            Assert.False(node.TryGetProperty("isChecked", out _));
            Assert.False(node.TryGetProperty("isSelected", out _));
            Assert.False(node.TryGetProperty("selectionGroup", out _));
            Assert.False(node.TryGetProperty("optionKey", out _));
            Assert.False(node.TryGetProperty("selectedKey", out _));
        }

        await job.ReleaseAsync();
    }
}
