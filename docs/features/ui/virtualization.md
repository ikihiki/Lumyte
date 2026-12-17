# UI：固定長の仮想化一覧

全件を一度に部品にする必要はありません。行の高さが一定なら、表示位置から必要な行を計算できます。

部品別の使い方：[ItemsRepeater](components/items-repeater.md)

## 1万件から見える行を作る

注文一覧の行を押し、下の注文番号を確かめてください。表示位置ではなく、選んだ注文の ID を覚えます。

<!-- lumyte:example id=rows kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI.Collections;
using Lumyte.UI;
using static Lumyte.UI.Collections.Compose;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

var rows = Enumerable.Range(1, 10000).Select(i => $"注文 {i:00000}").ToArray();
var selected = Signal.Create<string?>(null);
return UiPreview.WithText(font =>
    Stack(spacing: 4)[
        ListBox<string>(items: rows, keySelector: key => key, height: 144,
            virtualization: new UiItemVirtualization(24, 2),
            onSelectionChanged: key => selected.Value = key,
            itemTemplate: key => Text(value: key, height: 24, layoutProvider: font)),
        Text(value: selected.Value ?? "注文を選んでください", height: 28, layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
example.MovePointer(new(50, 85));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 1) throw new InvalidOperationException("Expected click 1: operation.");
```

高さ144の枠には高さ24の行が6行入ります。`UiItemVirtualization(24, 2)` の2は表示範囲の前後に余分に用意する行数です。
項目の配列自体は全件分あります。減らすのは同時に作る部品の数です。

## 手元での実行と検証

フォントファイルをIDの後へ明示指定してください。フォント・native libraryがなければ失敗し、代替実装へ切り替えません。

## 実行環境と操作

10,000件のデータをコピーし、有限の表示範囲と前後2件だけを実体化するHeadlessアプリです。フォントとParley providerを明示し、UseDiagnosticsと通常の入力leaseによって画面外キーを選択します。件数は構造の検証であり性能の測定値ではありません。

```sh
dotnet run --project build -c Release -- --target Test --suite ui --feature virtualization
dotnet run --project build -c Release -- --target Test --suite ui --feature virtualization --aot
```

高さの自動測定、TreeView、DataGridは対象外です。

標準モードは画面外キーの表示と選択、eviction後の新しい接続ID、項目追加後のキーanchorと選択、通常wheelを確認します。schema 10のitem-keyとbring-itemはsource-generated JSONを実行時に往復し、同じ処理をNativeAOTでも実行します。

既存のHTTP Diagnosticsサービスへ接続するoperatorモードもあります。UseDiagnostics自体はsocketを開かないため、接続先transportは別途明示構成します。指定したsessionとtargetだけに制御leaseを取得します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -- --id features/ui/virtualization.md#workflow font.ttf --remote http://localhost:5000/ SESSION_ID TARGET_ID
```

このモードは指定先のlistというTestIdに対し、9999というモデルキーを表示・選択します。標準のHeadless実行だけをHTTP疎通の検証とは扱いません。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using System.Text.Json;
using Lumyte.Diagnostics.UI.Automation.Client;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Lumyte.Graphics.Text.Parley;
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Diagnostics;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Automation;
using Lumyte.UI.Collections;
using Lumyte.UI.Media.Parley;
using static Lumyte.UI.Application.Compose;
using static Lumyte.UI.Collections.Compose;
using static Lumyte.UI.Media.Compose;

if (args.Length is not (1 or 5))
{
    Console.Error.WriteLine("Usage: Lumyte.UI.Virtualization.Sample <explicit-font.ttf> [--remote base-url session-id target-id]");
    return 2;
}

if (args.Length == 5)
{
    if (args[1] != "--remote")
    {
        return 2;
    }

    using var http = new HttpClient { BaseAddress = new Uri(args[2]) };
    await using var remote = new UiAutomationDiagnosticsClient(http, Guid.Parse(args[3]));
    var targetId = Guid.Parse(args[4]);
    if (!(await remote.ListTargetsAsync()).Any(target => target.Id == targetId))
    {
        throw new InvalidOperationException("The requested diagnostic target is unavailable.");
    }

    await using UiRemoteControl control = await remote.AcquireControlAsync(targetId);
    await control.Page.GetByTestId("list").GetByItemKey("9999").BringIntoViewAsync();
    await control.Page.GetByTestId("list").SelectOptionAsync("9999");
    Console.WriteLine("Typed HTTP key reveal and selection passed.");
    return 0;
}

var wire = new UiRemotePlan(10, "bring-item", [new("test-id", Value: "list"), new("item-key", Value: "9999")]);
byte[] encoded = JsonSerializer.SerializeToUtf8Bytes(wire, UiAutomationJsonContext.Default.UiRemotePlan);
if (UiRemoteSchema.ParsePlan(System.Text.Encoding.UTF8.GetString(encoded)).SchemaVersion != 10)
{
    throw new InvalidOperationException("The source-generated schema-ten runtime metadata failed.");
}

using var engine = new ParleyTextEngine2D();
string family;
using (FileStream font = File.OpenRead(args[0]))
{
    family = engine.AddFont(font);
}

var provider = new ParleyTextLayoutProvider(engine, new() { FontFamily = family });
UiApplicationWindowContext? context = null;
var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
int templates = 0;
string? selected = null;
string[] items = Enumerable.Range(0, 10000).Select(index => index.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();
UiApplicationBuilder builder = UiApplication.CreateBuilder([]);
builder.UseHeadless(new() { ClientSize = new(400, 240) });
builder.UseDiagnostics(new() { Target = new() { AllowInput = true } });
Lumyte.UI.Collections.Compose.Definitions.ListBox<string> CreateList(string[] model) => ListBox<string>(
    items: model,
    keySelector: item => item,
    itemTemplate: item =>
    {
        templates++;
        return Text(value: item, layoutProvider: provider, height: 24);
    },
    selectedKey: selected,
    onSelectionChanged: key => selected = key,
    virtualization: new UiItemVirtualization(24, 2),
    testId: "list",
    height: 240);
builder.UseWindows(_ => [Window(
    "main",
    "Virtualization",
    root: value =>
    {
        context = value;
        return CreateList(items);
    },
    initialClientSize: new(400, 240),
    onOpened: _ => opened.TrySetResult())]);
await using UiApplication app = builder.Build();
Task running = app.RunAsync();
await opened.Task.WaitAsync(TimeSpan.FromSeconds(15));
var page = new UiAutomationPage(context!.Automation);
await page.GetByTestId("list").GetByItemKey("9999").BringIntoViewAsync();
await page.GetByTestId("list").SelectOptionAsync("9999");
await context.Automation.RunOnUiThreadAsync(surface =>
{
    var list = (ListBoxElement<string>)surface.RootElement;
    if (list.SelectedKey != "9999" || templates > 30 || list.Children[0].Children[0].Children.Count > 14)
    {
        throw new InvalidOperationException("Offscreen key selection failed bounded realization.");
    }

    return true;
});
UiAutomationId evicted = await context.Automation.RunOnUiThreadAsync(surface => surface.CaptureAutomationSnapshot().Nodes.Single(node => node.OptionKey == "9999").Id);
await page.GetByTestId("list").GetByItemKey("0").ClickAsync();
await page.GetByTestId("list").GetByItemKey("9999").ClickAsync();
await context.Automation.RunOnUiThreadAsync(surface =>
{
    UiAutomationId fresh = surface.CaptureAutomationSnapshot().Nodes.Single(node => node.OptionKey == "9999").Id;
    if (fresh == evicted)
    {
        throw new InvalidOperationException("An evicted item reused its old attachment identity.");
    }

    var list = (ListBoxElement<string>)surface.RootElement;
    ScrollController scroll = ((ScrollViewElement)list.Children[0]).Controller;
    float before = scroll.Offset;
    surface.Rebuild(CreateList(new[] { "inserted" }.Concat(items).ToArray()));
    surface.UpdateLayout();
    if (scroll.Offset != before + 24 || list.SelectedKey != "9999")
    {
        throw new InvalidOperationException("Reset did not restore the first visible key anchor and selected model key.");
    }

    if (list.Children[0].Children[0].Children.Count > 15)
    {
        throw new InvalidOperationException("Reset exceeded the viewport, overscan and single-pin structural bound.");
    }

    return true;
});
await page.GetByTestId("list").ScrollAsync(new(0, -48));
await context.Automation.RunOnUiThreadAsync(surface =>
{
    surface.CaptureAutomationSnapshot();
    ScrollController scroll = ((ScrollViewElement)surface.RootElement.Children[0]).Controller;
    if (scroll.Offset != 239736)
    {
        throw new InvalidOperationException("Wheel input did not commit through the ordinary lease and viewport.");
    }

    return true;
});
await app.StopAsync();
await running;
Console.WriteLine("Fixed-extent bounded realization and lease-owned key selection passed.");
return 0;
```

<!-- lumyte:arguments -->
```csharp
[global::Lumyte.Documentation.Tests.DocumentationTestAssets.FontFile]
```
