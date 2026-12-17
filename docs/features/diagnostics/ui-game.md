# UI診断：ゲームAgent

このコードはIDを指定して実行します。必要なOS・native library・接続先がなければ失敗し、別の実装へ切り替えません。接続先と認証情報は実行時に明示してください。トークンを文書へ埋め込まないでください。

## 実行環境と操作

既存診断サーバー、ゲームAgent、このサンプル用の型付きOperatorを別プロセスで動かします。ゲームはUIを一つ公開し、専用モードとして外部の物理入力をUIへ転送しません。bounded queueでownerへ戻し、通常frameと通常Dispatchで処理します。

```sh
## 認証tokenを環境変数へ設定し、既存サーバーを起動する。
dotnet run --project src/Diagnostics/Lumyte.Diagnostics.Server -c Release
## 別terminal。game tokenはサーバーと同じ値を設定済みとする。
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/diagnostics/ui-game.md#workflow http http://127.0.0.1:5000 none
## MagicOnionの場合は magiconion http://127.0.0.1:5001 none
## GPU readbackを公開する場合は末尾を vulkan または wgpu にする。
```

[サーバーの設定](../../../src/Diagnostics/Lumyte.Diagnostics.Server/README.md)に従って、別のGameToken／OperatorTokenを使います。tokenをURLやlogへ含めません。GPUの場合は受付前にpipelineを準備し、公開後のJob期限を延長しません。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/diagnostics/ui-operator.md#workflow http://127.0.0.1:5000 /tmp/ui-remote.png
```

Operatorは対象発見、control取得、Click、成功indicatorのExpect、Enter、件数確認、許可されていればPNG取得、control解放を行います。PNGは対象surfaceの新しい実描画・GPU完了・readbackから取得します。別Window、装飾、他のHosted surfaceは含みません。

### 自動確認

server、game、operatorをReleaseでbuildした後に実行します。必要なSlang・SDK・GPU driverは通常のUIサンプルと同じです。

```sh
python3 tools/diagnostics/ui-automation-smoke.py
python3 tools/diagnostics/ui-automation-smoke.py --gpu vulkan
python3 tools/diagnostics/ui-automation-smoke.py --gpu wgpu
```

各実行でHTTP／MagicOnionを確認し、process ID、保存回数2回、終了処理を記録します。GPUでは分割取得したPNGのCRC、240×160寸法、成功indicatorの64画素も検査します。tokenは実行時生成し保存しません。

2026-10-29に両transport、GPUなし、Vulkan／wgpu（Mesa lavapipe）の全経路が成功しました。BrowserのHTTP Agentも別途確認しています。実機GPUロスト、Native AOT、最適化したWasm native buildは未検証です。終了はBeginStop後にframeを進め、実際のJob・host清掃を待ってからUIとGPUを返します。使用中GPUを待機取消だけで解放する処理はありません。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using System.Diagnostics;
using System.Numerics;
using Lumyte.Diagnostics;
using Lumyte.Diagnostics.Transport;
using Lumyte.Diagnostics.Transport.Http;
using Lumyte.Diagnostics.Transport.MagicOnion;
using Lumyte.Diagnostics.UI.Automation;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Lumyte.UI;
using Lumyte.UI.Automation;
using Lumyte.UI.SampleSupport;
using Microsoft.Extensions.DependencyInjection;

string transport = args.Length > 0 ? args[0] : "http";
var address = new Uri(args.Length > 1 ? args[1] : "http://127.0.0.1:5000");
string gpu = args.Length > 2 ? args[2] : "none";
string token = Environment.GetEnvironmentVariable("LUMYTE_DIAGNOSTICS_GAME_TOKEN") ?? throw new InvalidOperationException("Set the game enrollment token.");
var services = new ServiceCollection();
services.AddLumyteDiagnostics(options =>
{
    options.Enabled = true;
    options.AllowedLogCategoryPrefixes = ["Lumyte.Diagnostics.UI.Automation"];
    options.AllowedActivitySourceNames = ["Lumyte.Diagnostics.UI.Automation"];
    options.TraceSampleRatio = 1;
});
services.AddDiagnosticExecutionPoint<BeforeUiAutomation>("ui.before-automation");
services.AddUiAutomationDiagnostics<BeforeUiAutomation>();
services.AddDiagnosticAgent<BeforeUiAutomation>();
if (transport == "http")
{
    services.AddHttpDiagnosticTransport(options =>
    {
        options.BaseAddress = address;
        options.GameToken = token;
    });
}
else if (transport == "magiconion")
{
    services.AddMagicOnionDiagnosticTransport(options =>
    {
        options.Endpoint = address;
        options.GameToken = token;
    });
}
else
{
    throw new ArgumentException("Choose http or magiconion.");
}

await using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
await using AsyncServiceScope scope = provider.CreateAsyncScope();
IServiceProvider game = scope.ServiceProvider;
UiAutomationDiagnosticsRuntime runtime = game.GetRequiredService<UiAutomationDiagnosticsRuntime>();
IDiagnosticPump<BeforeUiAutomation> pump = game.GetRequiredService<IDiagnosticPump<BeforeUiAutomation>>();
DiagnosticAgent<BeforeUiAutomation> agent = game.GetRequiredService<DiagnosticAgent<BeforeUiAutomation>>();
using VulkanDevice? vulkan = gpu == "vulkan" ? VulkanDevice.Create() : null;
using WgpuDevice? wgpu = gpu == "wgpu" ? WgpuDevice.Create() : null;
IGraphicDevice? device = vulkan is not null ? vulkan : wgpu;
int saves = 0;
using UiSurface surface = UiAutomationExercise.CreateSurface(() => Console.WriteLine($"Save count: {++saves}"));
surface.SetViewport(new(240, 160));
if (device is not null)
{
    // Prepare the backend pipeline before admitting jobs with a ten-second execution limit.
    _ = UiSampleScreenshot.CaptureAsync(device, surface, Vector2.One, CancellationToken.None).AsTask().GetAwaiter().GetResult();
}

var host = new UiQueuedAutomationHost(surface);
IUiAutomationHost published = device is null ? host : new UiSampleScreenshotHost(host, CaptureAsync, CaptureFrameAsync);
using UiAutomationDiagnosticRegistration registration = runtime.Register("settings", surface, published, new() { AllowInput = true, AllowScreenshots = device is not null });
game.GetRequiredService<DiagnosticTelemetry>().Start();
pump.Activate();
long frame = 0;
try
{
    using var connect = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    agent.ConnectAsync(connect.Token).GetAwaiter().GetResult();
    Console.WriteLine($"Connected: {transport}, session={agent.SessionId:D}");
    Task run = agent.RunAsync();
    long started = Stopwatch.GetTimestamp();
    while (!run.IsCompleted && Stopwatch.GetElapsedTime(started) < TimeSpan.FromMinutes(2))
    {
        var current = new DiagnosticFrame(frame++, Stopwatch.GetTimestamp());
        pump.Pump(current, new(TimeSpan.FromMilliseconds(2), 16));
        runtime.Advance(current);
        host.AdvanceFrame();
        Thread.Sleep(5);
    }

    if (run.IsFaulted)
    {
        _ = run.Exception;
        Console.WriteLine("Diagnostic connection ended; stopping UI jobs.");
    }
}
finally
{
    runtime.NotifySessionClosed(agent.SessionId);
    runtime.BeginStop();
    while (!runtime.IsStopped)
    {
        runtime.Advance(new(frame++, Stopwatch.GetTimestamp()));
        host.AdvanceFrame();
        Thread.Sleep(1);
    }

    host.DisposeAsync().AsTask().GetAwaiter().GetResult();
    runtime.Dispose();
    pump.Deactivate();
    agent.DisposeAsync().AsTask().GetAwaiter().GetResult();
    Console.WriteLine("UI diagnostic cleanup completed.");
}

async ValueTask<UiAutomationCapturedFrame> CaptureFrameAsync(CancellationToken cancellationToken)
{
    ValueTask<UiAutomationCapturedFrame> capture = await host.RunOnUiThreadAsync(target => UiSampleScreenshot.CaptureFrameAsync(device!, target, Vector2.One, cancellationToken), cancellationToken);
    return await capture;
}

async ValueTask<byte[]> CaptureAsync(CancellationToken cancellationToken)
{
    ValueTask<byte[]> capture = await host.RunOnUiThreadAsync(target => UiSampleScreenshot.CaptureAsync(device!, target, Vector2.One, cancellationToken), cancellationToken);
    return await capture;
}
```

## 補助コード 1

<!-- lumyte:declarations -->
```csharp
internal sealed class BeforeUiAutomation;
```
