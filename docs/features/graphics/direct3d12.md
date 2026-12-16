# Direct3D 12とWARP

[ブラウザー版を実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/graphics/browser/index.html) ／ [Graphics：WebGPUの対応機能](browser.md)

ブラウザー版は描画を始める前に、今のブラウザーでどのGPU機能を使えるかを調べます。下のローカル版とは実行環境が異なります。

このコードはIDを指定して実行します。必要なOS・native library・接続先がなければ失敗し、別の実装へ切り替えません。

## 実行環境と操作

Direct3D 12 / WARP を生成し、共通の `GraphicsExercises` を実行する host です。
通常は `caps`、GPU 転送は `commands`、全契約検証は `suite`、三角形の表示は `window` を選びます。
Agility SDK は一般版 `1.620.1`（SDK 620）が既定です。ビルド引数 `--agility-channel Preview` で
`1.722.0-preview`（SDK 722）へ切り替えられます。Preview の実行には Windows の開発者モードが必要です。
結果には実際の device の SDK version を表示します。

```powershell
dotnet run --project build -c Release -- --target Compile --project samples/Lumyte.Documentation.Runner --agility-channel Stable
dotnet run --project samples/Lumyte.Documentation.Runner -c Release --no-build -- --id features/graphics/direct3d12.md#workflow warp commands
dotnet run --project samples/Lumyte.Documentation.Runner -c Release --no-build -- --id features/graphics/direct3d12.md#workflow hardware commands
```

プレビュー版へ切り替える場合は、上のビルドコマンドの `Stable` を `Preview` に変更して再ビルドします。
`--no-build` での実行は最後にビルドした版を使用します。

Windows、MSVC、Windows SDK が必要です。[バックエンドの対応範囲](../../../src/Graphics/Lumyte.Graphics.Direct3D12/README.md)も参照してください。

### ウィンドウ表示

一般版 SDK でビルドした後、`window` を指定するとネイティブウィンドウにカラー三角形を描画します。
ウィンドウのリサイズに合わせて swapchain を再構成し、閉じると GPU 資源と HWND を順に解放します。

```powershell
dotnet run --project build -c Release -- --target Compile --project samples/Lumyte.Documentation.Runner --agility-channel Stable
dotnet run --project samples/Lumyte.Documentation.Runner -c Release --no-build -- --id features/graphics/direct3d12.md#workflow hardware window
```

`warp window` で WARP を明示選択できます。デバッグレイヤーを有効にし、Present 成功数を標準出力に記録します。
この環境では一般版 SDK 620・実 GPU による三角形表示と連続 Present を確認しました。
Preview の部分プログラムの実行確認とは独立した結果です。

### Vulkan 共通 exercise

`suite` を付けると Vulkan と同じ command、pipeline、shader binding、depth/stencil、間接 draw／dispatch、semaphore、render graph の検証を実行します。
描画先はオフスクリーン texture で、readback の画素・計算結果を照合します。

```powershell
dotnet run --project samples/Lumyte.Documentation.Runner -c Release --no-build -- --id features/graphics/direct3d12.md#workflow hardware suite
```

Preview 専用の PSO 分離は、Preview で再ビルドした後に `partial` で明示します。
対応ドライバーと開発者モードが必要です。非対応環境では通常 PSO へ切り替えず、エラーになります。

```powershell
dotnet run --project build -c Release -- --target Compile --project samples/Lumyte.Documentation.Runner --agility-channel Preview
dotnet run --project samples/Lumyte.Documentation.Runner -c Release --no-build -- --id features/graphics/direct3d12.md#workflow hardware suite partial
```

一般版の window モードは実 GPU で表示確認済みです。Stable の WARP（debug layer 有効）では suite と同じ共通 exercise 全体もテスト済みです。Preview の部分プログラムは未実行です。
画面表示の接続は `Direct3D12Device.CreateSurface(hwnd)` を使用します。既存 HWND を渡し、window と message loop は呼び出し元で管理してください。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Direct3D12.Sample;
using Lumyte.Graphics.Samples;

if (!OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("Direct3D 12 requires Windows.");
    return 1;
}

string backend;
string exercise;
bool partial = args.Contains("partial");
string[] selections = args.Where(value => value != "partial").ToArray();
try
{
    if (args.Count(value => value == "partial") > 1 || selections.Length > 2)
    {
        throw new ArgumentException("Usage: hardware|warp [caps|suite|window|exercise] [partial]");
    }

    backend = Select(selections.ElementAtOrDefault(0) ?? "hardware", ["hardware", "warp"], "backend");
    exercise = Select(selections.ElementAtOrDefault(1) ?? "caps", ["caps", .. GraphicsExercises.Names, "suite", "window"], "exercise");
}
catch (ArgumentException exception)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}

if (exercise == "window")
{
    return WindowSample.Run(backend == "warp", partial);
}

using var owner = Direct3D12Device.Create(new() { UseWarp = backend == "warp", EnablePartialGraphicsPrograms = partial });
IGraphicDevice device = owner;
await GraphicsExercises.RunAsync(device, exercise, Console.WriteLine);
Console.WriteLine($"PASS: Agility SDK {owner.SdkVersion}, partial programs: {owner.PartialGraphicsProgramsEnabled}.");
return 0;

static string Select(string? value, string[] choices, string title)
{
    return value is not null && choices.Contains(value, StringComparer.Ordinal) ? value : throw new ArgumentException($"Unknown {title}: {value}.");
}
```

## 補助コード 1

<!-- lumyte:declarations -->
```csharp
using System.Runtime.Versioning;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Samples;
using Lumyte.Platform.Windows;
using Lumyte.Windowing.Abstractions;

namespace Lumyte.Graphics.Direct3D12.Sample;

internal static class WindowSample
{
    internal static int Run(bool warp, bool partial)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
        {
            throw new PlatformNotSupportedException("The window sample requires Windows 10 version 1809 or later.");
        }

        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
                {
                    RunWindow(warp, partial);
                }
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null)
        {
            Console.Error.WriteLine(failure);
            return 1;
        }

        return 0;
    }

    [SupportedOSPlatform("windows10.0.17763")]
    private static void RunWindow(bool warp, bool partial)
    {
        using var platform = new WindowsPlatform();
        using IWindow window = platform.CreateWindow(new() { Title = $"Lumyte DirectX 12 — {(warp ? "WARP" : "Hardware")}", ClientSize = new(960, 640) });
        using IDisposable retained = window.RetainNativeTarget();
        using var device = Direct3D12Device.Create(new() { UseWarp = warp, EnablePartialGraphicsPrograms = partial, EnableDebugLayer = true });
        using IGraphicsSurface surface = device.CreateSurface(((WindowsWindow)window).Hwnd);
        using IGraphicsSwapchain swapchain = surface.CreateSwapchain(new() { Width = (uint)window.State.PixelSize.Width, Height = (uint)window.State.PixelSize.Height, Format = TextureFormat.Bgra8Unorm });
        using IGraphicsShader vertex = device.CreateShader(ShaderArtifact.LoadEmbedded(typeof(WindowSample).Assembly, "Lumyte.Shaders.triangle-vertex.lshader"));
        using IGraphicsShader fragment = device.CreateShader(ShaderArtifact.LoadEmbedded(typeof(PipelineExercise).Assembly, "Lumyte.Shaders.color-fragment.lshader"));
        using IGraphicsPipeline pipeline = device.CreateGraphicsPipeline(new() { VertexShader = vertex, FragmentShader = fragment });
        window.Show();
        ulong frames = 0;
        while (!platform.IsQuitRequested && window.State.Lifetime == WindowLifetime.Open)
        {
            platform.PumpEvents();
            if (window.State.Lifetime != WindowLifetime.Open)
            {
                break;
            }

            WindowPixelSize size = window.State.PixelSize;
            if (size.Width <= 0 || size.Height <= 0)
            {
                Thread.Sleep(20);
                continue;
            }

            if (swapchain.Configuration.Width != size.Width || swapchain.Configuration.Height != size.Height)
            {
                swapchain.Reconfigure(swapchain.Configuration with { Width = (uint)size.Width, Height = (uint)size.Height });
            }

            DrawFrame(device, swapchain, pipeline);
            frames++;
            if (frames == 1 || frames % 300 == 0)
            {
                Console.WriteLine($"Presented {frames} DirectX 12 frames; SDK {device.SdkVersion}; {size.Width}x{size.Height}; partial={device.PartialGraphicsProgramsEnabled}.");
            }
        }
    }

    private static void DrawFrame(IGraphicDevice device, IGraphicsSwapchain swapchain, IGraphicsPipeline pipeline)
    {
        SurfaceAcquireResult acquired = swapchain.AcquireNextFrameAsync().AsTask().GetAwaiter().GetResult();
        using IGraphicsSurfaceFrame frame = acquired.Frame ?? throw new InvalidOperationException($"Acquire failed: {acquired.Status}");
        using IGraphicsTextureView view = frame.Texture.CreateView();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
        commands.Barrier(new TextureBarrierDesc { Texture = frame.Texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = color });
        IRenderEncoder render = commands.BeginRenderPass(new() { ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(0.025, 0.04, 0.075, 1) }] });
        try
        {
            render.SetPipeline(pipeline);
            render.SetRenderState(new() { ColorTargets = [new()], Rasterization = new() { Cull = CullMode.None } });
            render.SetViewport(new(0, 0, frame.Texture.Width, frame.Texture.Height, 0, 1));
            render.SetScissor(new(0, 0, frame.Texture.Width, frame.Texture.Height));
            render.SetBlendConstant(new(0, 0, 0, 0));
            render.SetStencilReference(0);
            render.Draw(3);
        }
        finally
        {
            render.End();
        }

        commands.Barrier(new TextureBarrierDesc { Texture = frame.Texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.Present, Before = color, After = default });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        SurfaceStatus presented = frame.Present();
        if (presented is not (SurfaceStatus.Success or SurfaceStatus.Suboptimal))
        {
            throw new InvalidOperationException($"Present failed: {presented}");
        }

        submission.WaitAsync().AsTask().GetAwaiter().GetResult();
        frame.WaitForReleaseAsync().AsTask().GetAwaiter().GetResult();
    }
}
```
