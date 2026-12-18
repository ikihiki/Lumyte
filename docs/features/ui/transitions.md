# UI：表示と画面遷移の演出

ボタンの出入りには `isPresent`、ページ全体の交換にはナビゲーションの遷移を使います。

**[ブラウザーで実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/ui/transitions-browser/index.html)**（WebGPU対応）

[ブラウザーで遷移を比較する](transitions-browser.md)では、同時に重ねる場合と順番に表示する場合を試せます。

まず演出なしで[ページ遷移](navigation.md)を確認します。次に、消える要素の最終状態と現れる要素の初期状態を決めます。見た目の重なりと入力を受け付ける時間は別々に確認します。

## 手元での実行と検証

## 実行環境と操作

`dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/transitions.md#workflow`で、通常のComposition、`isPresent`へのSignal引数、共有key付きDIページを実行します。Headlessでは画像captureを省略し、論理commit、`VisualCompletion`のSkipped結果、旧scopeの解放、Automationによる終了を確認します。同じsampleをstrict Native AOTでも実行します。

`TransitionScene.cs`はBrowser sampleと共有します。重なった子を持つPanelのenter/exit、Hosted Popupのexit、ページ間の半透明な共有要素を定義します。`ManualClock`と長い準備期限はGPU検証で時間を固定するための設定です。通常アプリは既定clockと既定の期限を使えます。利用者がruntimeやframe更新を管理する必要はありません。

```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;

var shown = Signal.Create(true);
var content = Panel(isPresent: shown,
    transitions: new UiElementTransitions
    {
        Enter = FadeIn(Duration.FromSeconds(0.15)),
        Exit = FadeOut(Duration.FromSeconds(0.15)),
    })[Rectangle(width: 80, height: 40)];
```

`shown.Value = false`で入力を止めて退出し、終了後にlayoutから外れます。treeから直接削除した場合は即時detachです。ページ間の演出は`UiNavigationOptions.Transitions`で別に設定します。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using Lumyte.UI.Application;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Automation;
using Lumyte.UI.Navigation;
using Lumyte.UI.Transitions.SampleSupport;

var scene = new TransitionScene();
UiApplicationBuilder builder = UiApplication.CreateBuilder(args).UseHeadless();
scene.Configure(builder);
await using UiApplication app = builder.Build();
scene.Application = app;
Task running = app.RunAsync();
using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
while (app.State == UiApplicationState.Starting)
{
    if (app.Completion.IsCompleted)
    {
        await app.Completion;
    }

    await Task.Delay(1, deadline.Token);
}

await WaitAsync(() => scene.Navigation?.CaptureSnapshot().Phase == UiNavigationPhase.Idle && scene.Entered == 1);
await app.Dispatcher.InvokeAsync(() => scene.PopupOpen.Value = true);
await WaitAsync(() => scene.Context!.Popups.CapturePopups().Any(popup => popup.State == Lumyte.UI.Windowing.UiPopupState.Open) || scene.PopupClosed != 0);
if (scene.PopupClosed != 0)
{
    throw new InvalidOperationException($"Popup did not open: {scene.PopupCloseCode}");
}

await app.Dispatcher.InvokeAsync(() => scene.PopupOpen.Value = false);
await WaitAsync(() => scene.PopupClosed == 1);
await new UiAutomationPage(scene.Context!.Automation).GetByTestId("next").ClickAsync();
UiVisualTransitionResult visual = await scene.LastRequest!.VisualCompletion.WaitAsync(deadline.Token);
if (visual.Status != UiVisualTransitionStatus.Skipped || visual.Code != "capture-unavailable")
{
    throw new InvalidOperationException("Headless visual fallback did not preserve the navigation outcome.");
}

await WaitAsync(() => scene.Navigation!.CaptureSnapshot().Phase == UiNavigationPhase.Idle && scene.Disposed == 1);
await new UiAutomationPage(scene.Context.Automation).GetByTestId("quit").ClickAsync();
await running.WaitAsync(deadline.Token);
if (scene.Disposed != 2)
{
    throw new InvalidOperationException("Page scopes did not retire exactly once.");
}

Console.WriteLine("UI transitions smoke passed: static Compose, presence fallback, visual completion, DI scope retirement and ordinary automation.");

async Task WaitAsync(Func<bool> condition)
{
    while (!await app.Dispatcher.InvokeAsync(condition, deadline.Token))
    {
        await Task.Delay(1, deadline.Token);
    }
}
```

## TransitionScene

<!-- lumyte:declarations -->
```csharp
using Lumyte.UI;
using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Navigation;
using Lumyte.UI.Navigation;
using Lumyte.UI.Windowing;
using Microsoft.Extensions.DependencyInjection;
using static Lumyte.UI.Application.Compose;
using static Lumyte.UI.Application.Navigation.UiPageWindows;
using static Lumyte.UI.Compose;

namespace Lumyte.UI.Transitions.SampleSupport;

internal sealed class TransitionScene
{
    internal ManualClock Clock { get; } = new();

    internal UiApplication? Application { get; set; }

    internal UiApplicationWindowContext? Context { get; set; }

    internal IUiNavigator? Navigation { get; set; }

    internal UiNavigationRequest? LastRequest { get; set; }

    internal Signal<bool> PopupOpen { get; } = Signal.Create(false);

    internal int PopupClosed { get; set; }

    internal string PopupCloseCode { get; set; } = string.Empty;

    internal Signal<SRgba<float>> GroupColor { get; } = Signal.Create(new SRgba<float>(0, 0, 1, 1));

    internal Signal<SRgba<float>> PageColor { get; } = Signal.Create(new SRgba<float>(1, 1, 0, 1));

    internal Signal<bool> ShowGroup { get; } = Signal.Create(true);

    internal int Exited { get; set; }

    internal int Entered { get; set; }

    internal int Created { get; set; }

    internal int Disposed { get; set; }

    internal void Configure(UiApplicationBuilder builder, bool sequential = false, bool sameContent = false)
    {
        builder.Configure(new() { AnimationClock = Clock, Motion = new() { MaximumSnapshotPixels = sameContent ? 1 : 8 * 1024 * 1024, MaximumSnapshotBytes = sameContent ? 8 : 64 * 1024 * 1024, PreparationTimeout = TimeSpan.FromSeconds(30), MaximumVisualLifetime = TimeSpan.FromSeconds(180) } });
        builder.Services.AddSingleton(this);
        builder.Services.AddScoped<PageLifetime>();
        UiPageKey<UiNoArgs> details = builder.MapPage<PageLifetime>("/details", (context, lifetime) =>
        {
            _ = lifetime;
            Navigation = context.Activation.Navigation;
            return Stack()[
                Rectangle(width: 80, height: 40, fill: PageColor),
                Stack(orientation: UiOrientation.Horizontal, height: 40)[Rectangle(width: 100, height: 40, fill: new SRgba<float>(1, 1, 1, 1)), Rectangle(width: 80, height: 40, fill: sameContent ? new SRgba<float>(1, 0, 0, 0.5f) : new SRgba<float>(0, 0, 1, 0.5f), sharedElementKey: new UiSharedElementKey("photo"))],
                Button(width: 160, height: 40, testId: "quit", onClick: () => Application!.RequestStop())[Button.Background()[Array.Empty<Widget>()]]];
        });
        UiPageKey<UiNoArgs> home = builder.MapPage<PageLifetime>("/", (context, lifetime) =>
        {
            _ = lifetime;
            Navigation = context.Activation.Navigation;
            return Stack()[
                Panel(width: 80, height: 40, testId: "fade", isPresent: ShowGroup, transitions: new UiElementTransitions { Enter = sameContent ? null : new(new() { Opacity = 0 }, new(), Duration.FromSeconds(1), easing: AnimationEasing.Linear), Exit = sameContent ? null : new(new(), new() { Opacity = 0 }, Duration.FromSeconds(1), easing: AnimationEasing.Linear) }, onEntered: () => Entered++, onExited: () => Exited++)[Rectangle(width: 80, height: 40, fill: new SRgba<float>(1, 0, 0, 1)), Rectangle(width: 80, height: 40, fill: GroupColor)],
                Panel(width: 180, height: 40)[Rectangle(width: 40, height: 40, fill: new SRgba<float>(0, 1, 0, 1)), Rectangle(width: 40, height: 40, fill: new SRgba<float>(1, 0, 0, 0.5f), sharedElementKey: new UiSharedElementKey("photo"))],
                Button(key: "anchor-next", width: 160, height: 40, testId: "next", onClick: () => LastRequest = context.Activation.Navigation.RequestNavigate(details, default))[Button.Background()[Array.Empty<Widget>()]],
                Lumyte.UI.Windowing.Compose.Popup(key: "menu", anchor: "anchor-next", isOpen: PopupOpen, presentation: PopupPresentation.Hosted, onDismiss: _ => PopupOpen.Value = false, onClosed: PopupDidClose)[Panel(width: 80, height: 40, transitions: new UiElementTransitions { Exit = new(new(), new() { Opacity = 0 }, Duration.FromSeconds(1), easing: AnimationEasing.Linear) })[Rectangle(width: 80, height: 40, fill: new SRgba<float>(0, 0, 1, 1))]]];
        });
        builder.UseWindows(_ => [Window("main", "Transitions", initialClientSize: new(240, 180), content: services => new Observed(Page(home, options: new() { Transitions = new() { Enter = sequential ? new(new() { Opacity = 0 }, new(), Duration.FromSeconds(1), easing: AnimationEasing.Linear) : null, Exit = sequential ? new(new(), new() { Opacity = 0 }, Duration.FromSeconds(1), easing: AnimationEasing.Linear) : null, Order = sequential ? UiPageTransitionOrder.ExitThenEnter : UiPageTransitionOrder.Together, ConnectSharedElements = true, ConnectedDuration = Duration.FromSeconds(1), ConnectedEasing = AnimationEasing.Linear } })(services), this))]);
    }

    private void PopupDidClose(UiPopupClosed result)
    {
        PopupClosed++;
        PopupCloseCode = $"{result.Reason};{result.Code}";
    }

    private sealed class PageLifetime : IDisposable
    {
        private readonly TransitionScene _scene;

        public PageLifetime(TransitionScene scene)
        {
            _scene = scene;
            scene.Created++;
        }

        public void Dispose() => _scene.Disposed++;
    }

    private sealed class Observed(IUiApplicationContent inner, TransitionScene scene) : IUiApplicationContent, IUiApplicationGraphicsContent
    {
        public bool IsStopped => inner.IsStopped;

        public ValueTask InitializeAsync(UiApplicationWindowContext context, CancellationToken cancellationToken)
        {
            scene.Context = context;
            return inner.InitializeAsync(context, cancellationToken);
        }

        public void Advance() => inner.Advance();

        public void BeginStop() => inner.BeginStop();

        public ValueTask RetireAsync() => inner.RetireAsync();

        public ValueTask ReleaseAsync() => inner.ReleaseAsync();

        public ValueTask RebuildGraphicsAsync(UiApplicationWindowContext context) => (inner as IUiApplicationGraphicsContent)?.RebuildGraphicsAsync(context) ?? ValueTask.CompletedTask;
    }
}
```
