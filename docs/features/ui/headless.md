# UI：ウィンドウなしで入力をテストする

クリックに反応するかを調べるだけなら、OSのウィンドウやGPUを使わずに、`UiSurface` に直接入力を渡せます。
実際の画面と見比べるには[最初のボタン](getting-started.md)を開いてください。

## ボタンの内側と外側を押す

「内側を押す」でクリック数が増え、幅が80と160の間で切り替わります。「外側を押す」ではどちらも変わりません。
このプレビューはWebGPUを使いません。

<!-- lumyte:example id=hit-test kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var clicks = Signal.Create(0);
var surface = new UiSurface(() =>
    Stack(orientation: UiOrientation.Horizontal)[
        Button(width: clicks.Value % 2 == 0 ? 80 : 160, height: 48,
            onClick: () => clicks.Value++)
    ]);
preview.Own(surface);
surface.SetViewport(new(240, 100));
surface.UpdateLayout();

void Press(float x)
{
    var point = new Vector2(x, 24);
    surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, point));
    surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, point));
    surface.UpdateTree();
    surface.UpdateLayout();
}

preview.Text("クリック数", () => clicks.Value);
preview.Text("ボタンの幅", () => surface.RootElement.Children[0].Bounds.Width);
preview.Button("内側を押す", () => Press(20));
preview.Button("外側を押す", () => Press(200));
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("内側を押す");
preview.Invoke("外側を押す");
if (clicks.Value != 1 || surface.RootElement.Children[0].Bounds.Width != 160)
{
    throw new InvalidOperationException("Only the press inside the button should resize it.");
}
```

入力の前に配置を計算し、同じ座標に押下と解放を送ります。座標20はどちらの幅でも内側、200は常に外側です。
画面の描画に頼らず、処理が呼ばれた回数と更新後の寸法を別々に確かめられます。

## 手元での実行と検証

アプリの起動・終了や時間の経過まで含めるときは `UseHeadless()` を使います。
下の例では自動クリックの後に `ManualClock` を0.5秒ずつ進めます。幅は80 → 120 → 160、高さは48 → 56 → 64と変化し、中間の通知と完了がそれぞれ1回発生します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -- --id features/ui/headless.md#workflow
```

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.Signals;
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Automation;
using static Lumyte.UI.Application.Compose;
using static Lumyte.UI.Compose;

int clicks = 0;
int completed = 0;
var clock = new ManualClock();
var target = Signal.Create<float?>(80);
int timelineEvents = 0;
var heightChannel = AnimationChannel<float?>.Create();
var timeline = new AnimationTimelineBuilder();
timeline.Add(Duration.Zero, new Tween<float?>(48, 64, Duration.FromSeconds(1), UiAnimationInterpolators.Nullable(AnimationInterpolators.Float), AnimationEasing.Linear), heightChannel);
timeline.AddEvent(Duration.FromSeconds(0.5), "middle");
UiAnimationClip clip = Animate(timeline.Build(), onEvent: _ => timelineEvents++);
UiApplicationWindowContext? context = null;
var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
UiApplicationBuilder builder = UiApplication.CreateBuilder(args).Configure(new() { AnimationClock = clock }).UseHeadless();
builder.UseWindows(_ => [Window(
    "main",
    "Headless",
    root: value =>
    {
        context = value;
        return Button(width: Animate(target, Duration.FromSeconds(1), UiAnimationInterpolators.Nullable(AnimationInterpolators.Float), AnimationEasing.Linear, () => completed++), height: clip.Value(heightChannel, (float?)48), testId: "save", onClick: () =>
        {
            clicks++;
            target.Value = 160;
        });
    },
    onOpened: _ => opened.TrySetResult())]);
await using UiApplication app = builder.Build();
Task run = app.RunAsync();
await opened.Task.WaitAsync(TimeSpan.FromSeconds(10));
await new UiAutomationPage(context!.Automation).GetByTestId("save").ClickAsync();
using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
await WaitAsync(() => context.View.CurrentSurface!.HasRunningAnimations && !context.View.CurrentSurface.HasPendingAnimationUpdates);
await app.Dispatcher.InvokeAsync(() => clock.Advance(Duration.FromSeconds(0.5)));
await WaitAsync(() => context.View.CurrentSurface!.Root.Width == 120 && context.View.CurrentSurface.Root.Height == 56 && timelineEvents == 1);
await app.Dispatcher.InvokeAsync(() => clock.Advance(Duration.FromSeconds(0.5)));
await WaitAsync(() => completed == 1 && context.View.CurrentSurface!.Root.Width == 160);
await app.Dispatcher.InvokeAsync(() =>
{
    if (context.View.CurrentSurface!.Root.Height != 64 || clip.State != AnimationPlaybackState.Completed || timelineEvents != 1)
    {
        throw new InvalidOperationException("Timeline channels or marker delivery did not follow the application clock.");
    }

    if (context.View.CurrentSurface.HasRunningAnimations || context.View.CurrentSurface.HasPendingAnimationUpdates)
    {
        throw new InvalidOperationException("Completed animations retained frame work.");
    }
});
await app.StopAsync();
await run;
if (clicks != 1)
{
    throw new InvalidOperationException("Headless automation did not invoke the callback exactly once.");
}

Console.WriteLine("UI application headless smoke passed: automatic animation frames, manual clock, intermediate/final layout, typed timeline channel, marker, completion and orderly stop.");

async Task WaitAsync(Func<bool> condition)
{
    while (!await app.Dispatcher.InvokeAsync(condition, deadline.Token))
    {
        await Task.Delay(1, deadline.Token);
    }
}
```
