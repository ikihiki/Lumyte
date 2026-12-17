# UI：項目と単一選択

候補を並べて比較するなら `ListBox`、普段は選択結果だけを見せるなら `ComboBox` が向いています。

部品別の使い方：[ListBox](components/list-box.md) ／ [ComboBox](components/combo-box.md)

## 配送先を一つ選ぶ

「東京」と「大阪」を押し分け、下の配送先が変わることを確かめます。項目を選ぶだけで、まだ注文は確定しません。

<!-- lumyte:example id=palette kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI.Collections;
using Lumyte.UI;
using static Lumyte.UI.Collections.Compose;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

var selected = Signal.Create<string?>("東京");
return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(12)])[
        ListBox<string>(items: new[] { "東京", "大阪" },
            keySelector: city => city, selectedKey: selected.Value,
            onSelectionChanged: city => selected.Value = city, height: 88,
            itemTemplate: city => Text(value: city, height: 38, layoutProvider: font)),
        Text(value: $"配送先：{selected.Value}", layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
example.MovePointer(new(32, 68));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 1) throw new InvalidOperationException("Expected click 1: operation.");
```

選択は行番号ではなく `keySelector` が返すキーで覚えます。並べ替えても同じ項目を指せるよう、一意で変化しない値を使います。
行が多い場合は[固定長の仮想化](virtualization.md)も参照してください。

<!-- docs:from-component list-box -->

## 手元での実行と検証

フォントファイルをIDの後へ明示指定してください。フォント・native libraryがなければ失敗し、代替実装へ切り替えません。

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using System.Text.Json;
using Lumyte.Composition;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Input.Abstractions;
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Diagnostics;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Automation;
using Lumyte.UI.Collections;
using Lumyte.UI.Controls.Windowing;
using Lumyte.UI.Media.Parley;
using Lumyte.UI.Windowing;
using static Lumyte.UI.Application.Compose;
using static Lumyte.UI.Collections.Compose;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: Lumyte.UI.Collections.Sample <explicit-font.ttf>");
    return 2;
}

using var engine = new ParleyTextEngine2D();
using (FileStream font = File.OpenRead(args[0]))
{
    engine.AddFont(font);
}

var provider = new ParleyTextLayoutProvider(engine);
UiApplicationWindowContext? context = null;
var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
int changes = 0;
string[] items = ["alpha", "beta", "gamma", "delta", "epsilon", "zeta", "eta", "theta"];
UiApplicationBuilder builder = UiApplication.CreateBuilder([]);
builder.UseHeadless(new() { ClientSize = new(400, 400) });
builder.UseDiagnostics(new() { Target = new() { AllowInput = true } });
builder.UseWindows(_ => [Window(
    "main",
    "Collections",
    root: value =>
{
    context = value;
    var popupHost = new CollectionPopupHost(value.Popups, () => value.PopupOwner);
    Lumyte.UI.Collections.Compose.Definitions.ItemsRepeater<string> header = ItemsRepeater<string>(items: new[] { "header" }, keySelector: item => item)[
        ItemsRepeaterFactory<string>().Item()[
            (item, owner) => Text(value: item, layoutProvider: provider, height: 24)]];
    Lumyte.UI.Collections.Compose.Definitions.ListBox<string> list = ListBox<string>(items: items, keySelector: item => item, selectedKey: "alpha", testId: "list", height: 96)[
        ListBoxFactory<string>().Item()[
            (item, owner) => Text(value: item, layoutProvider: provider, height: 24)]];
    CompositionSlotAssignment<Lumyte.UI.Collections.Compose.Definitions.ComboBox<string>> selectedItem = ComboBoxFactory<string>().SelectedItem()[
        (item, owner) => Text(value: item, layoutProvider: provider, height: 24)];
    Lumyte.UI.Collections.Compose.Definitions.ComboBox<string> combo = ComboBox<string>(items: items, keySelector: item => item, popupHost: popupHost, popupSize: new System.Numerics.Vector2(180, 120), selectedKey: "alpha", onSelectionChanged: _ => changes++, testId: "combo")[
        ComboBoxFactory<string>().Item()[
            (item, owner) => Text(value: item, layoutProvider: provider, height: 24)],
        selectedItem,
        ComboBoxFactory<string>().Empty()[owner => Text(value: "Choose", layoutProvider: provider, height: 24)]];
    return Stack()[header, list, combo];
},
    initialClientSize: new(400, 400),
    onOpened: _ => opened.TrySetResult())]);
await using UiApplication app = builder.Build();
Task running = app.RunAsync();
await opened.Task.WaitAsync(TimeSpan.FromSeconds(15));
var page = new UiAutomationPage(context!.Automation);
await page.GetByTestId("list").SelectOptionAsync("beta");
await using (IUiAutomationInputLease listLease = await context.Automation.AcquireInputAsync())
{
    await context.Automation.RunOnUiThreadAsync(surface =>
    {
        UiAutomationNode list = surface.CaptureAutomationSnapshot().Nodes.Single(node => node.TestId == "list");
        var owner = (ListBoxElement<string>)surface.FindElement(list.Id)!;
        listLease.Dispatch(surface, new UiWheelInput(new(10, 50), new(0, 48)));
        if (((ScrollViewElement)owner.Children[0]).Controller.Offset <= 0)
        {
            throw new InvalidOperationException("List wheel did not use the actual viewport.");
        }

        return true;
    });
}

await page.GetByTestId("combo").ClickAsync();
Guid popupId = Guid.Empty;
for (int frame = 0; frame < 30 && popupId == Guid.Empty; frame++)
{
    await context.Automation.NextFrameAsync();
    await app.Dispatcher.InvokeAsync(() => popupId = context.Popups.CapturePopups().FirstOrDefault(popup => popup.State == UiPopupState.Open)?.Id ?? Guid.Empty);
}

if (popupId == Guid.Empty)
{
    throw new InvalidOperationException("Combo popup failed to open through ordinary input.");
}

IUiAutomationHost popupAutomation = await app.Dispatcher.InvokeAsync(() => context.GetPopupAutomation(popupId));
await using (IUiAutomationInputLease lease = await popupAutomation.AcquireInputAsync())
{
    await popupAutomation.RunOnUiThreadAsync(surface =>
    {
        lease.Dispatch(surface, new UiKeyInput(Key.ArrowDown, true));
        lease.Dispatch(surface, new UiKeyInput(Key.ArrowDown, false));
        lease.Dispatch(surface, new UiKeyInput(Key.Enter, true));
        lease.Dispatch(surface, new UiKeyInput(Key.Enter, false));
        return true;
    });
}

await context.Automation.NextFrameAsync();
await app.Dispatcher.InvokeAsync(() =>
{
    UiSurface surface = context.View.CurrentSurface!;
    UiAutomationNode node = surface.CaptureAutomationSnapshot().Nodes.Single(node => node.TestId == "combo");
    if (((ComboBoxElement<string>)surface.FindElement(node.Id)!).SelectedKey != "beta" || changes != 1)
    {
        throw new InvalidOperationException("Popup did not commit exactly once into its selector owner.");
    }
});
await page.GetByTestId("combo").ClickAsync();
for (int frame = 0; frame < 15; frame++)
{
    await context.Automation.NextFrameAsync();
}

Guid cancelPopup = await app.Dispatcher.InvokeAsync(() => context.Popups.CapturePopups().Single(popup => popup.State == UiPopupState.Open).Id);
IUiAutomationHost cancelHost = await app.Dispatcher.InvokeAsync(() => context.GetPopupAutomation(cancelPopup));
await using (IUiAutomationInputLease cancelLease = await cancelHost.AcquireInputAsync())
{
    await cancelHost.RunOnUiThreadAsync(surface =>
    {
        cancelLease.Dispatch(surface, new UiKeyInput(Key.Escape, true));
        cancelLease.Dispatch(surface, new UiKeyInput(Key.Escape, false));
        return true;
    });
}

for (int frame = 0; frame < 15; frame++)
{
    await context.Automation.NextFrameAsync();
}

await page.GetByTestId("combo").ClickAsync();
for (int frame = 0; frame < 15; frame++)
{
    await context.Automation.NextFrameAsync();
}

await app.Dispatcher.InvokeAsync(() => context.Popups.NotifyOutsidePress(context.PopupOwner));
for (int frame = 0; frame < 15; frame++)
{
    await context.Automation.NextFrameAsync();
}

await app.Dispatcher.InvokeAsync(() =>
{
    UiSurface surface = context.View.CurrentSurface!;
    surface.Rebuild(ListBox<string>(items: new[] { "gamma", "beta", "delta" }, keySelector: item => item, itemTemplate: item => Text(value: item, layoutProvider: provider, height: 24), selectedKey: "beta", testId: "reset-list"));
    surface.UpdateLayout();
    if (((ListBoxElement<string>)surface.RootElement).SelectedKey != "beta")
    {
        throw new InvalidOperationException("Typed item reset did not adopt its ordinal selection.");
    }
});

await app.Dispatcher.InvokeAsync(() =>
{
    UiRemotePlan plan = UiRemoteSchema.ParsePlan("{\"schemaVersion\":7,\"kind\":\"count\",\"locator\":[{\"kind\":\"role\",\"role\":\"listbox\"}]}");
    byte[] serialized = JsonSerializer.SerializeToUtf8Bytes(plan, UiAutomationJsonContext.Default.UiRemotePlan);
    if (UiRemoteSchema.ParsePlan(System.Text.Encoding.UTF8.GetString(serialized)).SchemaVersion != 7)
    {
        throw new InvalidOperationException("AOT schema metadata failed.");
    }
});

if (changes != 1)
{
    throw new InvalidOperationException("Cancellation must not emit selection callbacks.");
}

await app.StopAsync();
await running;
Console.WriteLine("C7 typed repeater/list/combo with explicit Parley and normal popup input passed.");
return 0;
```

<!-- lumyte:arguments -->
```csharp
[global::Lumyte.Documentation.Tests.DocumentationTestAssets.FontFile]
```
