# UI：レイアウト

ボタンを縦に並べるには `Stack` を使います。外側の余白は `Padding`、隣り合う子の間隔は `spacing` です。

部品別の使い方：[Stack](components/stack.md) ／ [Flex](components/flex.md) ／ [Grid](components/grid.md) ／ [Wrap](components/wrap.md) ／ [Panel](components/panel.md) ／ [SizedBox](components/sized-box.md) ／ [Separator](components/separator.md)

## 余白と間隔を見分ける

青いボタンを押すと、下のオレンジの帯だけが動きます。枠の左上からの距離は16のまま、部品の間隔が8と36で切り替わります。

<!-- lumyte:example id=columns kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var wide = Signal.Create(false);

return UiPreview.Show(() =>
    Stack(spacing: wide.Value ? 36 : 8, with: [Padding.All(16)])[
        Button(width: 144, height: 44, onClick: () => wide.Value = !wide.Value)[
            Rectangle(width: 144, height: 44, fill: SRgba<float>.Blue)],
        Rectangle(width: 220, height: 24, fill: SRgba<float>.Orange)
    ]);
```

<!-- lumyte:verify -->
```csharp
example.MovePointer(new(36, 36));
example.Click();
if (example.Snapshot.Revision != 1 || example.Record().Count == 0)
{
    throw new InvalidOperationException("The widget must receive the click and draw its result.");
}
```

## どの配置を使うか

- 順番に並べるだけなら `Stack`。残り幅を分けたいときは `Flex` と `Flex.Expanded()`。
- タグのように入らない項目を次の行へ送るなら `Wrap`。行どうしの間隔は `runSpacing`。
- 見出しと値を行ごとに揃えるなら `Grid`。親に列幅を、子の `Grid.Cell` に列番号を指定します。

部品の大きさと入力範囲を揃えるため、この例ではボタンと矩形を同じサイズにしました。
次は[関数コンポーネント](functions.md)で同じ形のボタンを再利用します。

## 手元での実行と検証

Flex・Wrap・Gridで配置し、通常入力とAutomationの座標が一致することを確認します。GPU・フォントは不要です。

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Automation;
using static Lumyte.UI.Application.Compose;
using static Lumyte.UI.Compose;

int clicks = 0;
UiApplicationWindowContext? context = null;
var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
UiApplicationBuilder builder = UiApplication.CreateBuilder([]).UseHeadless();
builder.UseWindows(_ => [Window(
    "main",
    "One-pass layout",
    root: value =>
{
    context = value;
    Lumyte.UI.CoreCompose.Definitions.Grid grid = Grid(with: [Flex.Expanded()], columnSpacing: 10, columns: new UiGridTrack[] { new(80), new(1, true) })[
        Button(testId: "action", automationName: "Action", onClick: () => clicks++, with: [Grid.Cell(), Align.Center()], width: 40, height: 30)[Rectangle(fill: new SRgba<float>(0.2f, 0.6f, 0.9f, 1))],
        Wrap(spacing: 4, runSpacing: 6, mainAxisAlignment: UiMainAxisAlignment.Center, runAlignment: UiMainAxisAlignment.SpaceEvenly, crossAxisAlignment: UiCrossAxisAlignment.Center, with: [Grid.Cell(column: 1)])[Rectangle(width: 30, height: 20, fill: new SRgba<float>(0.2f, 0.6f, 0.9f, 1)), Rectangle(width: 30, height: 20, fill: new SRgba<float>(0.2f, 0.6f, 0.9f, 1))]];
    return Flex(orientation: UiOrientation.Horizontal, spacing: 10, mainAxisAlignment: UiMainAxisAlignment.SpaceBetween, crossAxisAlignment: UiCrossAxisAlignment.Stretch, with: [Padding.All(8)])[SizedBox(width: 80, with: [Flex.Flexible()])[Rectangle(fill: new SRgba<float>(0.2f, 0.6f, 0.9f, 1))], grid];
},
    onOpened: _ => opened.TrySetResult())]);
await using UiApplication app = builder.Build();
Task run = app.RunAsync();
await opened.Task.WaitAsync(TimeSpan.FromSeconds(10));
var page = new UiAutomationPage(context!.Automation);
await page.GetByTestId("action").ClickAsync();
await app.Dispatcher.InvokeAsync(() =>
{
    UiSurface surface = context.View.CurrentSurface!;
    UiAutomationNode action = surface.CaptureAutomationSnapshot().Nodes.Single(node => node.TestId == "action");
    if (clicks != 1 || action.ContentBounds.Width != 40 || action.ContentBounds.Height != 30
        || action.ContentBounds.X <= 98 || action.ContentBounds.Y < 8)
    {
        throw new InvalidOperationException("Layout, input and automation body geometry diverged.");
    }

    var canvas = new Canvas2D();
    canvas.Begin();
    surface.Record(canvas);
    if (canvas.End().Count == 0)
    {
        throw new InvalidOperationException("The public C4 screen did not record.");
    }
});
await app.StopAsync();
await run;
Console.WriteLine("C4 headless layout passed: Flex weight/fit, Wrap alignment, Grid.Cell, modifiers, input, automation geometry and recording; no font or theme service.");
return 0;
```
