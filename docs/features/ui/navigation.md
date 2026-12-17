# UI：ページ遷移

別の画面へ進むときは、表示先の名前と、そこに渡すデータを一緒に決めます。

**[ブラウザーで実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/ui/navigation-browser/index.html)**（WebGPU対応）

「青ペン」か「ノート」を選びます。詳細には選んだ商品名と「終了」が表示されます。再読み込みしてもう一方を選ぶと、同じ詳細ページに別の商品名が渡ります。

## 一回だけ渡すデータ

商品名は今回の移動の引数です。`RequestNavigate(Details, new(name))` で渡し、詳細側で `GetArguments<DetailArguments>()` から受け取ります。ページをまたいで更新する値は[共有モデル](pages.md)と比較してください。

最初にホームを登録し、クリック時に `RequestNavigate` で詳細を要求します。要求した瞬間と切り替えが確定した瞬間は別です。画面固有のサービスは[ページ登録](pages.md)、見た目の変化は[遷移の演出](transitions.md)に分けます。

## 手元での実行と検証

## 実行環境と操作

`dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/navigation.md#workflow`で、DIを使わないproviderと標準Headless hostによるページ切替を実行します。AutomationでButtonを操作し、型付き引数、同じWindow内でのSurface交換、終了を検査します。

`ExamplePages.cs`はページproviderの実装例です。Native AOTでも同じ実行経路を検証します。

標準hostとの接続には任意の`Lumyte.UI.Application.Navigation`を明示参照し、`using Lumyte.UI.Application.Navigation;`を追加します。通常のApplication／driverへNavigation依存を追加しません。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using Lumyte.UI.Application;
using Lumyte.UI.Application.Headless;
using Lumyte.UI.Application.Navigation;
using Lumyte.UI.Automation;
using Lumyte.UI.Navigation;
using Lumyte.UI.Navigation.SampleSupport;

UiApplication? application = null;
var pages = new ExamplePages(() => application!.RequestStop());
var content = new UiNavigationApplicationContent(pages, navigator => navigator.RequestNavigate(ExamplePages.Home, default));
UiApplicationBuilder builder = UiApplication.CreateBuilder(args).UseHeadless().UseContent(_ => content);
await using UiApplication app = application = builder.Build();
Task running = app.RunAsync();
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
while (app.State == UiApplicationState.Starting)
{
    await Task.Delay(1, timeout.Token);
}

await WaitAsync(() => content.Navigation.CaptureSnapshot().Phase == UiNavigationPhase.Idle);
UiNavigationWindowSnapshot home = await app.Dispatcher.InvokeAsync(content.WindowContext.View.CaptureNavigationSnapshot);
await new UiAutomationPage(content.WindowContext.Automation).GetByTestId("next").ClickAsync();
await WaitAsync(() => content.Navigation.CaptureSnapshot().Phase == UiNavigationPhase.Idle && content.WindowContext.View.CaptureNavigationSnapshot().Current?.Route == "/details");
UiNavigationWindowSnapshot details = await app.Dispatcher.InvokeAsync(content.WindowContext.View.CaptureNavigationSnapshot);
if (home.Window != details.Window || home.Current!.SurfaceId == details.Current!.SurfaceId)
{
    throw new InvalidOperationException("Navigation did not exchange the surface inside the same window.");
}

await new UiAutomationPage(content.WindowContext.Automation).GetByTestId("quit").ClickAsync();
await running.WaitAsync(timeout.Token);
Console.WriteLine("UI navigation smoke passed: typed destination, fresh surface, stable window and orderly stop.");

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
using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.UI.Navigation.SampleSupport;

internal sealed class ExamplePages(Action requestStop, Func<string, Widget>? caption = null) : IUiPageActivationProvider
{
    internal static UiPageKey<UiNoArgs> Home { get; } = new("/");

    internal static UiPageKey<DetailArguments> Details { get; } = new("/details");

    public UiPageDestination Capture<TArgs>(UiPageKey<TArgs> key, TArgs arguments)
    {
        ArgumentNullException.ThrowIfNull(key);
        if ((key.Value == Home.Value && typeof(TArgs) == typeof(UiNoArgs)) || (key.Value == Details.Value && typeof(TArgs) == typeof(DetailArguments)))
        {
            return UiPageDestination.Capture(key, arguments, static value => value);
        }

        throw new ArgumentException("Unknown route or argument type.", nameof(key));
    }

    public IUiPageActivation Create(UiPageActivationContext context) => new Page(context, requestStop, caption);

    internal sealed record DetailArguments(string Message);

    private sealed class Page(UiPageActivationContext context, Action requestStop, Func<string, Widget>? caption) : IUiPageActivation
    {
        private Widget? _root;

        public bool IsPrepared => _root is not null;

        public Widget Root => _root ?? throw new InvalidOperationException("The page has not prepared.");

        public IUiPageLeaveGuard? LeaveGuard => null;

        public async ValueTask PrepareAsync(CancellationToken cancellationToken) => _root = await context.Dispatcher.InvokeAsync(Build, cancellationToken);

        public ValueTask RetireAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private Widget Build()
        {
            Widget Link(string id, string title, SRgba<float> color, Action click) =>
                Button(width: 160, height: 48, testId: id, automationName: title, onClick: click)[
                    Button.Background()[Rectangle(fill: color)],
                    caption?.Invoke(title) ?? Panel()];

            if (context.Destination.Route == Home.Value)
            {
                Widget Item(string id, string name) => Link(id, name, new SRgba<float>(0.5f, 0.5f, 0.5f, 1),
                    () => context.Navigation.RequestNavigate(Details, new(name)));
                return Stack(spacing: 8)[Item("next", "青ペン"), Item("notebook", "ノート")];
            }

            string item = context.Destination.GetArguments<DetailArguments>().Message;
            return Link("quit", $"{item} 終了", new SRgba<float>(0.25f, 0.5f, 0.75f, 1), requestStop);
        }
    }
}
```
