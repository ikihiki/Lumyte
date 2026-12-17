# UI：ブラウザーアプリの起動

標準ホストを使うと、入力・配置・描画を自分で繰り返す必要はありません。

**[ブラウザーで実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/ui/application-browser/index.html)**（WebGPU対応）

左上の灰色のボタンを押すとアプリが停止します。もう一度試すには再読み込みします。

起動には `UseBrowser()`、最初に出す画面には `UseRoot`、終了には `context.RequestStop` を使います。複数画面を扱うなら[ページ遷移](navigation.md)へ進みます。

[設定画面を実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/ui/application-browser/index.html?settings)すると、同じホストで[チュートリアルの完成例](tutorial/launch.md)に切り替わります。

## 手元での実行と検証

## 実行環境と操作

同じRunnerをIDで起動します。表示されたURLを開いてください。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/application-browser.md#workflow --port 8000
```

Wasmは全例で共有します。手動publishした場合は `wwwroot` 全体を配信し、`/ui/application-browser/index.html` を開きます。

Standard host sample. Input, layout, drawing and cleanup are owned by `UiApplication`.

The GPU smoke probe uses a 30-second screenshot deadline for software rendering in CI. Set `LUMYTE_BROWSER_CPU_THROTTLE=6` and `LUMYTE_BROWSER_CAPTURE_REPEATS=3` when running `verify-browser.mjs` to repeat the stress check. Application automation defaults remain unchanged.

The width is animated through a model Signal and an injected ManualClock. The GPU smoke test checks pixels at widths 160, 200 and 240 and dispatches freeze/resume lifecycle events around a ten-second clock jump to verify that suspended time is excluded. These test controls only move the model and borrowed clock; the application owns animation evaluation.

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Browser;
using Lumyte.UI.Application.Browser.Sample;
using static Lumyte.UI.Compose;


using var labels = args.Contains("--settings", StringComparer.Ordinal) ? new ParleyTextEngine2D() : null;
UiApplicationBuilder builder = UiApplication.CreateBuilder(args).Configure(new() { AnimationClock = BrowserProbe.Clock }).UseBrowser();
var settings = labels is null ? null : SettingsScreen.CreateRoot(labels);
builder.UseRoot(context =>
{
    BrowserProbe.Context = context;
    if (settings is not null)
    {
        return settings(context);
    }

    BrowserProbe.Width = Animate(BrowserProbe.Target, Duration.FromSeconds(1), UiAnimationInterpolators.Nullable(AnimationInterpolators.Float), AnimationEasing.Linear, () => BrowserProbe.Completed++);
    return Button(width: BrowserProbe.Width, height: 48, testId: "quit", onClick: context.RequestStop)[Button.Background()[Array.Empty<Widget>()], Rectangle(width: BrowserProbe.Width, height: 48, fill: new SRgba<float>(0.5f, 0.5f, 0.5f, 1))];
});
await using UiApplication app = builder.Build();
BrowserProbe.Application = app;
await app.RunAsync();
```

## 補助コード 1

<!-- lumyte:declarations -->
```csharp
using System.Runtime.InteropServices.JavaScript;
using Lumyte.Core.Time;
using Lumyte.Signals;
using Lumyte.UI.Automation;

namespace Lumyte.UI.Application.Browser.Sample;

/// <summary>Exposes the sample's automation PNG for the browser smoke test.</summary>
public static partial class BrowserProbe
{
    internal static ManualClock Clock { get; } = new();

    internal static Signal<float?> Target { get; } = Signal.Create<float?>(160);

    internal static UiAnimated<float?>? Width { get; set; }

    internal static int Completed { get; set; }

    internal static UiApplicationWindowContext? Context { get; set; }

    internal static UiApplication? Application { get; set; }

    /// <summary>Enables bounded capture diagnostics before application startup.</summary>
    /// <param name="sink">The metadata-only diagnostic transport installed by the capture runner.</param>
    [JSExport]
    public static void EnableCaptureDiagnostics([JSMarshalAs<JSType.Function<JSType.String>>] Action<string> sink) => Lumyte.UI.SampleSupport.UiCaptureDiagnostics.Enable(sink);

    /// <summary>Gets bounded capture events and pending stage observations.</summary>
    /// <returns>The diagnostic JSON snapshot.</returns>
    [JSExport]
    public static string GetCaptureDiagnostics() => Lumyte.UI.SampleSupport.UiCaptureDiagnostics.GetSnapshot();

    /// <summary>Gets the current animation value without evaluating time.</summary>
    /// <returns>The applied logical width.</returns>
    [JSExport]
    public static float GetWidth() => Width?.Peek() ?? 0;

    /// <summary>Gets the number of delivered final value notifications.</summary>
    /// <returns>The count.</returns>
    [JSExport]
    public static int GetCompletions() => Completed;

    /// <summary>Requests expansion through the independent model.</summary>
    /// <returns>The queued owner work.</returns>
    [JSExport]
    public static async Task ExpandAsync() => await Application!.Dispatcher.InvokeAsync(() => Target.Value = 240);

    /// <summary>Moves the borrowed test clock without manually advancing the surface.</summary>
    /// <param name="seconds">The positive elapsed time.</param>
    /// <returns>The queued owner work.</returns>
    [JSExport]
    public static async Task AdvanceAsync(double seconds) => await Application!.Dispatcher.InvokeAsync(() => Clock.Advance(Duration.FromSeconds(seconds)));

    /// <summary>Gets the owner state used by the browser smoke test.</summary>
    /// <returns>The lifecycle and target state.</returns>
    [JSExport]
    public static string GetState() => $"{Application?.State}; {Application?.Failure}";

    /// <summary>Tests that the first frame has been presented before the screenshot request.</summary>
    /// <returns>Whether the sample root is visible in committed geometry.</returns>
    [JSExport]
    public static bool IsPresented() => Application?.State == UiApplicationState.Running && Context is { } context && context.Windows.TryGetSnapshot(context.Window, out Lumyte.UI.Windowing.UiWindowSnapshot? snapshot) && snapshot is { IsVisible: true };

    /// <summary>Captures the actual application frame through its public automation host.</summary>
    /// <returns>The PNG encoded for the test bridge.</returns>
    [JSExport]
    public static async Task<string> CapturePngAsync()
    {
        var page = new UiAutomationPage(Context?.Automation ?? throw new InvalidOperationException("The sample has not opened its root."), new() { Timeout = TimeSpan.FromSeconds(30) });
        return Convert.ToBase64String(await page.ScreenshotAsync());
    }
}
```
