# UI：画像と進捗

処理がどこまで終わったかを表示するには `ProgressBar`、利用者が値を変える場合は [Slider](numeric.md) を使います。

部品別の使い方：[Text](components/text.md) ／ [Icon](components/icon.md) ／ [Image](components/image.md) ／ [ProgressBar](components/progress-bar.md) ／ [BusyIndicator](components/busy-indicator.md)

## 完了数を割合に変える

「1 件完了」を押すたびに処理済みの枚数とバーが一緒に増えます。4 件終えると「最初から」に変わります。

<!-- lumyte:example id=progress kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

var done = Signal.Create(0);
return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Button(width: 144, height: 40, onClick: () => done.Value = (done.Value + 1) % 5)[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.03f, 0.43f, 0.4f, 1))],
            Text(value: done.Value == 4 ? "最初から" : "1 件完了", layoutProvider: font, with: [Align.Center()])],
        Text(value: $"写真の取り込み　{done.Value} / 4", layoutProvider: font),
        ProgressBar(width: 240, height: 20, value: done.Value / 4f)
    ]);
```

<!-- lumyte:verify -->
```csharp
example.MovePointer(new(32, 32));
example.Click();
if (example.Snapshot.Revision != 1 || example.Record().Count == 0)
{
    throw new InvalidOperationException("The widget must receive the click and draw its result.");
}
```

整数どうしで割ると完了するまで0のままです。ここでは `4f` で割り、0から1の間の値にします。
下のローカル例では画像の読み込みと表示もまとめて確認できます。

<!-- docs:from-component progress-bar -->

## 手元での実行と検証

フォントファイルをIDの後へ明示指定してください。フォント・native libraryがなければ失敗し、代替実装へ切り替えません。

## 実行環境と操作

公開Composition factoryを標準Headless hostから実行し、実フォントの文字組み、画像未供給時の占有寸法、
vector icon、Signal進捗、借用ManualClockで動くBusyIndicatorを記録します。
フォントはアプリが明示供給し、OSフォントを暗黙検索しません。

```sh
dotnet run --project build -c Release -- --target Compile --project samples/Lumyte.UI.Media.Sample
dotnet run --project samples/Lumyte.Documentation.Runner -c Release --no-build -- --id features/ui/media.md#workflow tests/Graphics/Lumyte.Graphics.Text.Parley.Tests/Fonts/DejaVuSans.ttf
```

共通launcherの`--list`にも`ui-media`（`headless`）として登録しています。
`--sample ui-media -- tests/Graphics/Lumyte.Graphics.Text.Parley.Tests/Fonts/DejaVuSans.ttf`で同じ明示フォントを渡せます。

solutionをCompileした場合は共通runnerから検査と実行をまとめられます。

```sh
dotnet run --project build -c Release -- --target Test --suite ui --feature media --no-build --no-restore
```

既定の画像は未供給placeholderです。準備済み画像の供給例とGPU完了までの所有者保持は
[Media README](../../../src/UI/Lumyte.UI.Media/README.md)を参照してください。
このscenarioはGPUを作らず、Canvasへの実文字・icon・進捗命令の記録を確認します。
画像GPU統合試験とは区別します。

### 確認範囲

Linux x64、SDK 10.0.403でmanaged buildと実行、ILLink/ILC warnings-as-errorsのNativeAOT publishと
生成ELFの実行を確認しました。実フォントは同梱テストfixtureのDejaVuSansを明示供給しています。
画像のupload、差替え・unmount後のsnapshot、GPU完了待ちとretained/direct画素一致は
Graphics.TestsのUiMediaLifetimeTestsでVulkan/wgpuのsoftware Lavapipeにより確認しました。
Group alphaはDrawing2Dのcommand境界検査であり、追加effect passの画素試験ではありません。
Windows、Browser、hardware GPUでのMedia実行は未検証です。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using Lumyte.Core.Time;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Signals;
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Media;
using Lumyte.UI.Media.Parley;
using static Lumyte.UI.Application.Compose;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: Lumyte.UI.Media.Sample <explicit-font.ttf>");
    return 2;
}

using var engine = new ParleyTextEngine2D();
using (FileStream font = File.OpenRead(args[0]))
{
    engine.AddFont(font);
}

var provider = new ParleyTextLayoutProvider(engine);
var clock = new ManualClock();
var progress = Signal.Create(0.25);
var path = new PathBuilder2D();
path.MoveTo(new(0, 0));
path.LineTo(new(12, 0));
path.LineTo(new(6, 12));
path.Close();
var icon = IconSource.Vector(path.Build(), new(0, 0, 12, 12), PaintGraph2D.Solid(new(0.2f, 0.4f, 0.8f, 1)));
UiApplicationWindowContext? context = null;
var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
UiApplicationBuilder builder = UiApplication.CreateBuilder([]).Configure(new() { AnimationClock = clock }).UseHeadless();
builder.UseWindows(_ => [Window(
    "main",
    "Media",
    root: value =>
{
    context = value;
    return Stack(spacing: 4, with: [Padding.All(8)])[
        Text(value: "A real font paragraph wraps once at its final constrained width.", layoutProvider: provider, width: 180, testId: "text"),
        Image(placeholderSize: new System.Numerics.Vector2(24, 12), testId: "image"),
        Icon(source: icon, size: 20, automationName: "Status", testId: "icon"),
        ProgressBar(value: progress, testId: "progress"),
        BusyIndicator(automationName: "Loading", testId: "busy")];
},
    onOpened: _ => opened.TrySetResult())]);
await using UiApplication app = builder.Build();
Task run = app.RunAsync();
await opened.Task.WaitAsync(TimeSpan.FromSeconds(10));

// Opening a window does not guarantee that its first animation phase ran.
// Establish an observed owner-loop baseline before testing a fixed clock delta.
using var animationDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
double baseline = 0;
int baselineFrames = 0;
for (; baselineFrames < 120 && baseline == 0; baselineFrames++)
{
    await app.Dispatcher.InvokeAsync(() => clock.Advance(Duration.FromSeconds(0.125)), animationDeadline.Token);
    await context!.Automation.NextFrameAsync(animationDeadline.Token);
    baseline = await app.Dispatcher.InvokeAsync(
        () => context!.View.CurrentSurface!.RootElement.Children.OfType<BusyIndicatorElement>().Single().Phase,
        animationDeadline.Token);
}

if (baseline == 0)
{
    throw new InvalidOperationException("The application owner loop did not establish a busy animation baseline.");
}

await app.Dispatcher.InvokeAsync(() =>
{
    UiSurface surface = context!.View.CurrentSurface!;
    UiAutomationNode node = surface.CaptureAutomationSnapshot().Nodes.Single(value => value.TestId == "progress");
    if (node.Value != 0.25 || node.Actions != UiAutomationActions.None)
    {
        throw new InvalidOperationException("Read-only progress semantics were not published.");
    }

    progress.Value = 0.75;
    clock.Advance(Duration.FromSeconds(0.25));
});
double observedPhase = baseline;
int progressionFrames = 0;
for (; progressionFrames < 120 && observedPhase == baseline; progressionFrames++)
{
    await context!.Automation.NextFrameAsync(animationDeadline.Token);
    observedPhase = await app.Dispatcher.InvokeAsync(
        () => context!.View.CurrentSurface!.RootElement.Children.OfType<BusyIndicatorElement>().Single().Phase,
        animationDeadline.Token);
}

if (observedPhase == baseline)
{
    throw new InvalidOperationException($"The application owner loop did not advance busy phase: {baseline} -> {observedPhase}.");
}

Console.WriteLine($"Owner-driven busy phase passed: {baseline} -> {observedPhase}; baseline frames={baselineFrames}, progression frames={progressionFrames}.");
await app.Dispatcher.InvokeAsync(() =>
{
    UiSurface surface = context!.View.CurrentSurface!;
    var canvas = new Canvas2D();
    canvas.Begin();
    surface.Record(canvas);
    if (canvas.End().Count == 0 || surface.CaptureAutomationSnapshot().Nodes.Single(value => value.TestId == "progress").Value != 0.75)
    {
        throw new InvalidOperationException("The public media scenario did not record or apply its Signal update.");
    }
});
await app.StopAsync();
await run;
Console.WriteLine("Media headless scenario passed: real Parley layout, explicit image placeholder, vector icon, Signal progress, owner-driven busy clock and orderly cleanup.");
return 0;
```

<!-- lumyte:arguments -->
```csharp
[global::Lumyte.Documentation.Tests.DocumentationTestAssets.FontFile]
```
