# UI：ページ登録と依存関係

`MapPage` はページの識別子と、その画面を作る処理を結びます。

**[ブラウザーで実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/ui/pages-browser/index.html)**（WebGPU対応）

「幅 140」か「幅 220」を選びます。次の画面では選んだ値がラベルだけでなく、終了ボタンそのものの幅に反映されます。

## 画面をまたぐ値

一回の移動に付ける[商品の名前](navigation.md)と違い、この幅は複数ページが使う設定です。ホームが `state.Width.Value` を更新し、詳細は同じ `SampleState` を受け取って `Button` の `width` に渡します。ブラウザーを再読み込みすると、アプリ自体が新しくなります。

複数画面で使う設定は共有モデルに置きます。一方、詳細画面にしか必要のないサービスはそのページのスコープで受け取ります。ページごとに何を作り直すかを先に決めましょう。

## 手元での実行と検証

## 実行環境と操作

`dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/pages.md#workflow`で、`MapPage`の関数ページから`MapGroup`内の型付きclassページへ遷移します。constructorへ同じactivationのcontextとScoped serviceを注入し、非同期準備後のUI構築、同じWindow内のSurface交換、旧scopeの解放と終了時の全scope一回破棄をAutomationクリックで検証します。

`ExamplePages.cs`が登録とCompositionの実装、`SampleState.cs`が検証用の共有状態です。`ObservedWindow`はsampleの検証用にWindow contextを借用する薄いwrapperで、通常アプリでは`UseNavigation("/")`または`content: Page(home)`だけで起動できます。Native AOTでも同じコードをpublishして実行します。

共有モデルの `Width` Signal を Button の引数へ直接渡します。通常クリックで値を更新してから遷移し、UI側が購読と旧surface解放を管理します。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using Lumyte.UI.Application;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Application.Navigation;
using Lumyte.UI.Automation;
using Lumyte.UI.Navigation;
using Lumyte.UI.Pages.SampleSupport;

UiApplicationBuilder builder = UiApplication.CreateBuilder(args).UseHeadless();
SampleState state = ExamplePages.Configure(builder);
await using UiApplication app = builder.Build();
state.Stop = app.RequestStop;
Task running = app.RunAsync();
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
while (app.State == UiApplicationState.Starting)
{
    if (app.Completion.IsCompleted)
    {
        await app.Completion;
    }

    await Task.Delay(1, timeout.Token);
}

await WaitAsync(() => state.Navigation?.CaptureSnapshot().Phase == UiNavigationPhase.Idle && state.Context!.View.CaptureNavigationSnapshot().Current?.Route == "/");
UiNavigationWindowSnapshot home = await app.Dispatcher.InvokeAsync(state.Context!.View.CaptureNavigationSnapshot);
await new UiAutomationPage(state.Context.Automation).GetByTestId("next").ClickAsync();
await WaitAsync(() => state.Navigation!.CaptureSnapshot().Phase == UiNavigationPhase.Idle && state.Context.View.CaptureNavigationSnapshot().Current?.Route == "/details" && state.Disposed == 1);
UiNavigationWindowSnapshot details = await app.Dispatcher.InvokeAsync(state.Context.View.CaptureNavigationSnapshot);
if (home.Window != details.Window || home.Current!.SurfaceId == details.Current!.SurfaceId || state.Created != 2)
{
    throw new InvalidOperationException("DI pages did not exchange independent scopes and surfaces in the same window.");
}

await new UiAutomationPage(state.Context.Automation).GetByTestId("quit").ClickAsync();
await running.WaitAsync(timeout.Token);
if (state.Disposed != 2)
{
    throw new InvalidOperationException("The final page scope was not disposed exactly once.");
}

Console.WriteLine("UI DI pages smoke passed: inline and class pages, typed context, separate scopes, stable window and orderly stop.");

async Task WaitAsync(Func<bool> condition)
{
    while (!await app.Dispatcher.InvokeAsync(condition, timeout.Token))
    {
        await Task.Delay(1, timeout.Token);
    }
}
```

## ExamplePages

<!-- lumyte:declarations -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Navigation;
using Lumyte.UI.Navigation;
using Microsoft.Extensions.DependencyInjection;
using static Lumyte.UI.Application.Compose;
using static Lumyte.UI.Application.Navigation.UiPageWindows;
using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Pages.SampleSupport;

internal static class ExamplePages
{
    internal static SampleState Configure(UiApplicationBuilder builder, Action<UiApplicationWindowContext>? observe = null, Func<string, Widget>? caption = null)
    {
        var state = new SampleState { Caption = caption };
        builder.Services.AddSingleton(state);
        builder.Services.AddScoped<PageCounter>();
        UiPageKey<DetailArguments> details = builder.MapGroup("/details").MapPage<DetailsPage, DetailArguments>("/", static value => value);
        UiPageKey<UiNoArgs> home = builder.MapPage<PageCounter>("/", (context, counter) =>
        {
            _ = counter;
            state.Navigation = context.Activation.Navigation;
            Widget SizeOption(string id, int width) =>
                Button(width: state.Width, height: 48, testId: id, automationName: $"幅 {width}", onClick: () =>
                {
                    state.Width.Value = width;
                    context.Activation.Navigation.RequestNavigate(details, new("Typed DI page"));
                })[
                    Button.Background()[Rectangle(fill: new SRgba<float>(0.5f, 0.5f, 0.5f, 1))],
                    caption?.Invoke($"幅 {width}") ?? Panel()];
            return Stack(spacing: 8)[SizeOption("next", 140), SizeOption("wide", 220)];
        });
        builder.UseWindows(_ => [Window("main", "DI pages", content: services => new ObservedWindow(Page(home)(services), state, observe))]);
        return state;
    }

    private sealed record DetailArguments(string Message);

    private sealed class DetailsPage(UiPageContext injected, PageCounter counter) : IUiPage
    {
        public async ValueTask PrepareAsync(UiPageContext context, CancellationToken cancellationToken)
        {
            if (!ReferenceEquals(injected, context) || context.Activation.Destination.GetArguments<DetailArguments>().Message != "Typed DI page")
            {
                throw new InvalidOperationException("The page scope did not receive the typed activation context.");
            }

            await Task.Delay(1, cancellationToken).ConfigureAwait(false);
        }

        public Widget Build(UiPageContext context)
        {
            if (!context.Activation.Dispatcher.CheckAccess())
            {
                throw new InvalidOperationException("Page construction must run on the UI owner.");
            }

            counter.State.Navigation = context.Activation.Navigation;
            var state = counter.State;
            string label = $"{state.Width.Value} 終了";
            return Button(width: state.Width, height: 48, testId: "quit", automationName: label, onClick: state.Stop)[
                Button.Background()[Rectangle(fill: new SRgba<float>(0.25f, 0.5f, 0.75f, 1))],
                state.Caption?.Invoke(label) ?? Panel()];
        }
    }

    private sealed class PageCounter : IAsyncDisposable
    {
        public PageCounter(SampleState state)
        {
            State = state;
            state.Created++;
        }

        internal SampleState State { get; }

        public ValueTask DisposeAsync()
        {
            State.Disposed++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class ObservedWindow(IUiApplicationContent inner, SampleState state, Action<UiApplicationWindowContext>? observe) : IUiApplicationContent, IUiApplicationGraphicsContent
    {
        public bool IsStopped => inner.IsStopped;

        public ValueTask InitializeAsync(UiApplicationWindowContext context, CancellationToken cancellationToken)
        {
            state.Context = context;
            observe?.Invoke(context);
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

## SampleState

<!-- lumyte:declarations -->
```csharp
using Lumyte.Signals;
using Lumyte.UI.Application;
using Lumyte.UI.Navigation;

namespace Lumyte.UI.Pages.SampleSupport;

internal sealed class SampleState
{
    internal Func<string, Lumyte.UI.Compose.Definitions.Widget>? Caption { get; init; }

    internal UiApplicationWindowContext? Context { get; set; }

    internal IUiNavigator? Navigation { get; set; }

    internal Action Stop { get; set; } = static () => throw new InvalidOperationException("The sample has not started.");

    internal Signal<float?> Width { get; } = Signal.Create<float?>(160);

    internal int Created { get; set; }

    internal int Disposed { get; set; }
}
```
