# UI：スクロール

中身の方が表示枠より大きいときは `ScrollView` で見える部分を切り取ります。
外のボタンから位置を指定するには `ScrollController` を共有します。

部品別の使い方：[ScrollView](components/scroll-view.md) ／ [ScrollBar](components/scroll-bar.md)

## 1画面ずつ送る

「ページを送る」を押すと、配送先から注文内容へ移動します。もう一度押すと先頭に戻ります。

<!-- lumyte:example id=scroll-page kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var scroll = new ScrollController();
return UiPreview.WithLabels((font, _) =>
    Stack(spacing: 8, with: [Padding.All(12)])[
        Button(width: 160, height: 40,
            onClick: () => scroll.ScrollTo(scroll.Offset == 0 ? 80 : 0))[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.03f, 0.43f, 0.4f, 1))],
            Text(value: "ページを送る", layoutProvider: font, with: [Align.Center()])],
        ScrollView(controller: scroll, width: 248, height: 80)[
            Stack()[
                Text(value: "1 / 2　配送先：東京", height: 80, layoutProvider: font),
                Text(value: "2 / 2　注文：ノート 3 点", height: 80, layoutProvider: font)]]
    ], resource: scroll);
```

<!-- lumyte:verify -->
```csharp
example.MovePointer(new(32, 24));
example.Click();
if (example.Snapshot.Revision != 1 || example.Record().Count == 0)
{
    throw new InvalidOperationException("The widget must receive the click and draw its result.");
}
```

ここでは高さ80の枠に高さ160の内容を入れました。末尾での移動量は80です。
コントローラーは部品に貸しているだけなので、この例ではプレビュー終了時に破棄しています。

<!-- docs:from-component scroll-view -->

## 手元での実行と検証

フォントファイルをIDの後へ明示指定してください。フォント・native libraryがなければ失敗し、代替実装へ切り替えません。

## 実行環境と操作

Headless host上でScrollView、借用ScrollController、実体を持つScrollBarをGrid.Cellで配置する。
入れ子wheel残余、touch pan、BringIntoViewと実際のTextBoxを検証する。ScrollBarのthumbドラッグ、trackのページ移動、PageDownを通常の排他的入力leaseへ送り、controllerとcallbackを確認する。themeは不要。
文字layoutには明示的に借用するフォントファイルを渡す。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/scroll.md#workflow tests/Graphics/Lumyte.Graphics.Text.Parley.Tests/Fonts/DejaVuSans.ttf
dotnet run --project build -- Test --suite ui --feature scroll
dotnet run --project build -- Test --suite ui --feature scroll --aot
```

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using Lumyte.Graphics.Text.Parley;
using Lumyte.Input.Abstractions;
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.TextEditing.Parley;
using static Lumyte.UI.Application.Compose;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: Lumyte.UI.Scroll.Sample <explicit-font.ttf>");
    return 2;
}

using var engine = new ParleyTextEngine2D();
string family;
using (FileStream font = File.OpenRead(args[0]))
{
    family = engine.AddFont(font);
}

var provider = new ParleyUiTextLayoutProvider(engine, new() { FontFamily = family });
using var outer = new ScrollController();
using var inner = new ScrollController();
UiApplicationWindowContext? context = null;
var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
UiApplicationBuilder builder = UiApplication.CreateBuilder([]).UseHeadless(new() { ClientSize = new(400, 300) }).UseTextInput(_ => provider);
builder.UseWindows(_ => [Window(
    "main",
    "Scroll",
    root: value =>
{
    context = value;
    return Grid(columns: new UiGridTrack[] { new(1, true), new(20) })[
        ScrollView(controller: outer, with: [Grid.Cell()])[Stack()[
            ScrollView(controller: inner, height: 80)[SizedBox(height: 100)],
            SizedBox(height: 300),
            new Lumyte.UI.TextEditing.Compose.Definitions.TextBox { Text = "IME", IsReadOnly = true, LayoutProvider = provider, Width = 100, Height = 30, TestId = "editor" },
            Button(width: 100, height: 30, testId: "last")]],
        ScrollBar(controller: outer, testId: "scrollbar", with: [Grid.Cell(column: 1)])];
},
    initialClientSize: new(200, 100),
    onOpened: _ => opened.TrySetResult())]);
await using UiApplication app = builder.Build();
Task run = app.RunAsync();
await opened.Task.WaitAsync(TimeSpan.FromSeconds(10));
await context!.Automation.NextFrameAsync();
await context.Automation.NextFrameAsync();
await using (Lumyte.UI.Automation.IUiAutomationInputLease lease = await context!.Automation.AcquireInputAsync())
{
    await app.Dispatcher.InvokeAsync(() =>
    {
        UiSurface surface = context!.View.CurrentSurface!;
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        surface.Dispatch(new UiWheelInput(new(10), new(0, 50)));
        if (inner.Offset != 20 || outer.Offset != 30)
        {
            throw new InvalidOperationException("Nested wheel residual diverged.");
        }

        outer.ScrollTo(0);
        inner.ScrollTo(0);
        surface.UpdateLayout();
        surface.Dispatch(new UiPointerInput(3, UiPointerPhase.Down, new(10, 60)) { Device = UiPointerDevice.Touch });
        surface.Dispatch(new UiPointerInput(3, UiPointerPhase.Move, new(10, 10)) { Device = UiPointerDevice.Touch });
        surface.Dispatch(new UiPointerInput(3, UiPointerPhase.Up, new(10, 10)) { Device = UiPointerDevice.Touch });
        outer.ScrollTo(0);
        surface.UpdateLayout();
        int changes = 0;
        outer.OnChanged = _ => changes++;
        UiAutomationNode barNode = surface.CaptureAutomationSnapshot().Nodes.Single(node => node.TestId == "scrollbar");
        System.Numerics.Vector2 barPoint = new(barNode.ActionableBounds.X + (barNode.ActionableBounds.Width / 2), barNode.ActionableBounds.Y + 5);
        bool down = lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Down, barPoint));
        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Move, barPoint + new System.Numerics.Vector2(0, 30)));
        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Up, barPoint + new System.Numerics.Vector2(0, 30)));
        if (outer.Offset <= 0 || changes != 1)
        {
            throw new InvalidOperationException($"Real scrollbar thumb input diverged: offset={outer.Offset}, changes={changes}, down={down}, bar={barNode.Bounds}, hit={surface.ProbeWheel(barPoint)}.");
        }

        float dragged = outer.Offset;
        lease.Dispatch(surface, new UiKeyInput(Key.PageDown, true));
        lease.Dispatch(surface, new UiKeyInput(Key.PageDown, false));
        if (outer.Offset <= dragged || changes != 2)
        {
            throw new InvalidOperationException("Real scrollbar keyboard input did not change the controller.");
        }

        outer.ScrollTo(0);
        surface.UpdateLayout();
        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Down, new(barPoint.X, barNode.ActionableBounds.Y + barNode.ActionableBounds.Height - 5)));
        lease.Dispatch(surface, new UiPointerInput(lease.PointerId, UiPointerPhase.Up, new(barPoint.X, barNode.ActionableBounds.Y + barNode.ActionableBounds.Height - 5)));
        if (outer.Offset != outer.Viewport)
        {
            throw new InvalidOperationException("Real scrollbar track input did not page.");
        }

        outer.OnChanged = null;
        UiAutomationNode editorNode = surface.CaptureAutomationSnapshot().Nodes.Single(node => node.TestId == "editor");
        var editor = (Lumyte.UI.TextEditing.TextBoxElement)surface.FindElement(editorNode.Id)!;
        surface.BringIntoView(editor, editor.ContentBounds);
        surface.TryFocus(editor);
        if (editor.CurrentLayout is null || !ReferenceEquals(surface.FocusedElement, editor))
        {
            throw new InvalidOperationException("The borrowed TextBox provider was not retained through scrolling.");
        }

        UiAutomationNode target = surface.CaptureAutomationSnapshot().Nodes.Single(node => node.TestId == "last");
        surface.BringIntoView(surface.FindElement(target.Id)!, new(0, 0, 100, 30));
        if (outer.Offset != outer.Maximum)
        {
            throw new InvalidOperationException("BringIntoView did not reveal the last button.");
        }
    });
}

await app.StopAsync();
await run;
Console.WriteLine("C5 headless nested wheel, touch pan, BringIntoView and real ScrollBar passed.");
return 0;
```

<!-- lumyte:arguments -->
```csharp
[global::Lumyte.Documentation.Tests.DocumentationTestAssets.FontFile]
```
