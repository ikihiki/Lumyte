# UI：ネイティブの入力と描画

既存の描画ループにUIを追加するときは、画面の大きさを決めてから入力を渡します。

**[ブラウザーで実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/ui/browser/index.html)**（WebGPU対応）

ブラウザー版で青とオレンジの部品を押して入力を試せます。下のネイティブ版はVulkanなどのローカル環境用です。

`SetViewport` で論理サイズを伝え、`UpdateLayout` で配置を確定し、`Dispatch` で入力を配送します。状態が変われば再び配置してから `Record` で描画を記録します。

## 手元での実行と検証

引数なしでは描画命令の記録だけを行います。実GPUを使う場合は`vulkan`または`wgpu`を明示してください。

## 実行環境と操作

`using static Lumyte.UI.Compose;`でPanel、Stack、RectangleとButtonの背景を組み立て、二つのviewportで再配置します。Window・RenderGraphを使わないoffscreenサンプルです。

GPUなしで構築・layout・Canvasへの記録を実行できます。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/rendering.md#workflow record-only
```

GPUなしのpointer-onlyはDown→領域外Move→内側Move→Upを配送し、callbackが一回だけ実行され、押下が解除されることを確認します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/rendering.md#workflow pointer-only
```

Vulkanまたはwgpuで描画し、作業ディレクトリに`ui-240x160.ppm`と`ui-320x220.ppm`を出力します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/rendering.md#workflow vulkan
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/rendering.md#workflow wgpu
```

ソースビルドにはリポジトリのSlang環境、GPU実行には各backendが利用できるdriverが必要です。PPMはRGBのP6形式で、ImageMagick等で変換できます。

サンプルがdevice、Renderer2D、target/view、command buffer、submission、readbackを所有します。CanvasのBegin/Endを呼び、UiSurface.RecordのsnapshotをRenderer2D.PrepareAsyncへ渡します。targetの状態遷移とClearはホスト側で行い、Submit後のWaitAsyncが完了してからcommand buffer、prepared batch、targetを解放します。

viewportごとに描画先全体をClearしてUIを描きます。連続frameでも前frameのUIに重ね続けず、そのframeの背景を再構成してください。同じtargetへ複数surfaceを重ねる場合は、最初だけClearし、残りは同じCanvasへ追記するかLoadで描画します。Record自身はClearしません。

[UIの利用方法](../../../src/UI/Lumyte.UI.Core/README.md)／[描画のADR](../../adr/ui/UI-0004-drawing-and-clipping.md)

### キーボードだけの確認

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/rendering.md#workflow keyboard-only
```

GPU・Window入力sourceを使わず、論理viewportのUpdateLayout後にTabでButtonへfocusを移し、SpaceのDown/Upを配送します。Clickが一回、Down中だけIsPressed=true、Up後にfalseになることを確認します。実WindowのfocusやOSキーの取得は後続host接続PRの範囲です。

### 実Windowの入力とDPI

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -- --id features/ui/rendering.md#workflow native
```

Windows（STA）または64-bit Linux/X11で、Wgpuの表示先へUIを提示します。色付きButtonのクリック、Tab／Shift-TabとSpace／Enterを扱い、クリック数をタイトルへ反映します。Window外の解放は取消です。標準sourceはWindow付きの取得列を使い、InputSystemのRecorded通知をqueueへ保存してUpdate終了後に配送します。

viewportはWindowの論理ClientSize、CanvasのscaleはWindow.State.Scale、Drawing2D targetのPixelScaleは1です。resizeは次frameでswapchainを再構成します。描画・入力に失敗した場合は通常更新を止め、Detach・GPUの完了と解放・surfaceのDispose・Window終了の順で清掃します。

2026-10-29はNativeサンプルのビルドとheadlessの統合fixtureを確認しました。Windows/X11 displayがないため、Native実機でのcapture・DPI変更・GPU提示は未確認です。BrowserのHosted例と確認範囲は[Browserサンプル](browser.md)を参照してください。

### 親RenderGraph・Resourcesの確認

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/rendering.md#workflow --render-graph vulkan
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/rendering.md#workflow --render-graph wgpu
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/rendering.md#workflow --resources vulkan
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/rendering.md#workflow --resources wgpu
```

`--render-graph`はResourcesなし、`--resources`はDIで設定した既存Drawing2D pipelineを使う独立した経路です。同じCPU layoutをCanvas2DとRenderGraphCanvas2Dへ記録し、同じ形式・DPI (1.5, 2)・Clear/Load条件でreadbackを厳密比較します。直接描画用とgraph用のtargetをそれぞれ3 frame再利用し、UI移動・削除後の背景復元を確認します。Load時は親graphにdisplay-linearの青い背景passを置き、UI、readbackの順で実行します。3D rendererは使用せず、tone mapping済み背景との合成境界を確認します。

2026-10-29にVulkanとwgpu（Mesa lavapipeのソフトウェアGPU）で上記4経路を実行しました。HotReloadとdevice世代切り替えはResourcesの統合fixture、Append/Compile/Recordの失敗・取消とcleanup再試行はUI／Drawing2Dのfixtureで検証します。実機GPUのdeviceロスト・復旧後の再描画は未検証です。

### Locatorによる自動操作

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/rendering.md#workflow --automation record-only
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/rendering.md#workflow --automation vulkan
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/rendering.md#workflow --automation wgpu
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/rendering.md#workflow native --automation
```

role/nameで保存Buttonを探し、Click、成功indicatorの表示、Enterによる二回目の保存、focusを確認します。専用モード中はOS入力をUIへ渡さず、通常のUiSurface.Dispatchを自動操作のleaseから使います。record-onlyはGPU不要です。

GPUのoffscreen経路は新しい描画frameの実readbackを`ui-automation.png`へ保存します。Native Windowの経路は提示も進め、`ui-native-automation.png`を保存して終了します。PNGには対象surfaceだけを含みます。GPUのcold pipeline準備を含めサンプルの期限は30秒、ライブラリの既定は5秒です。

2026-10-29にheadless、Vulkan／wgpu（Mesa lavapipe）の自動操作とPNG保存を確認しました。NativeのWindow経路はビルドを確認し、Windows/X11 displayがないため実機提示・操作は未検証です。UIレベルの合成入力の確認と、OS入力取得の確認は区別します。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using System.Numerics;
using System.Text;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Lumyte.Input.Abstractions;
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Automation;
using Lumyte.UI.SampleSupport;
using static Lumyte.UI.Compose;

if (args.Length == 0)
{
    args = ["record-only"];
}

if (args is ["--render-graph", "vulkan" or "wgpu"] or ["--resources", "vulkan" or "wgpu"])
{
    using VulkanDevice? graphVulkan = args[1] == "vulkan" ? VulkanDevice.Create() : null;
    using WgpuDevice? graphWgpu = args[1] == "wgpu" ? WgpuDevice.Create() : null;
    IGraphicDevice graphDevice = graphVulkan is not null ? graphVulkan : graphWgpu!;
    await UiGraphExercise.RunAsync(graphDevice, resources: args[0] == "--resources");
    return 0;
}

if (args is ["--automation", "record-only" or "vulkan" or "wgpu"])
{
    int savedCount = 0;
    using UiSurface automationUi = UiAutomationExercise.CreateSurface(() => savedCount++);
    automationUi.SetViewport(new(240, 160));
    await using var host = new UiSampleAutomationHost(automationUi, _ =>
    {
        automationUi.UpdateLayout();
        return ValueTask.CompletedTask;
    });
    if (args[1] == "record-only")
    {
        await UiAutomationExercise.RunAsync(host);
    }
    else
    {
        using VulkanDevice? captureVulkan = args[1] == "vulkan" ? VulkanDevice.Create() : null;
        using WgpuDevice? captureWgpu = args[1] == "wgpu" ? WgpuDevice.Create() : null;
        IGraphicDevice captureDevice = captureVulkan is not null ? captureVulkan : captureWgpu!;
        var screenshot = new UiSampleScreenshotHost(host, token => UiSampleScreenshot.CaptureAsync(captureDevice, automationUi, Vector2.One, token));
        await UiAutomationExercise.RunAsync(screenshot);
        var page = new UiAutomationPage(screenshot, new() { Timeout = TimeSpan.FromSeconds(30) });
        await File.WriteAllBytesAsync("ui-automation.png", await page.ScreenshotAsync());
        Console.WriteLine("Saved actual GPU readback to ui-automation.png.");
    }

    if (savedCount != 2)
    {
        throw new InvalidOperationException("Automation did not activate Save exactly twice.");
    }

    return 0;
}

if (args is ["native"] or ["native", "--automation"])
{
    return Lumyte.UI.Sample.NativeHost.Run(args.Length == 2);
}

if (args is not ["record-only"] and not ["pointer-only"] and not ["keyboard-only"] and not ["vulkan"] and not ["wgpu"])
{
    Console.Error.WriteLine("Usage: dotnet run --project samples/Lumyte.Documentation.Runner -- record-only|pointer-only|keyboard-only|vulkan|wgpu|native | --render-graph vulkan|wgpu | --resources vulkan|wgpu");
    return 1;
}

int clicks = 0;
Lumyte.UI.CoreCompose.Definitions.Rectangle accent = Rectangle(width: 72, height: 28, fill: new SRgba<float>(1, 0.3f, 0.1f, 0.7f));
Lumyte.UI.CoreCompose.Definitions.Rectangle header = Rectangle(width: 160, height: 24, fill: new SRgba<float>(0.2f, 0.6f, 1, 1));
Lumyte.UI.Controls.Compose.Definitions.Button button = Button(onClick: () => clicks++)[accent, Button.Background()[Rectangle(fill: new SRgba<float>(0.1f, 0.2f, 0.4f, 1))]];
Lumyte.UI.CoreCompose.Definitions.Rectangle overflow = Rectangle(width: 220, height: 200, fill: new SRgba<float>(0.3f, 1, 0.5f, 0.5f));
Lumyte.UI.CoreCompose.Definitions.Stack column = Stack(spacing: 12)[header, button, overflow];
Lumyte.UI.CoreCompose.Definitions.Panel root = Panel(clipToBounds: true)[column];
using var surface = new UiSurface(root);
if (args is ["pointer-only"])
{
    surface.SetViewport(new(240, 160));
    surface.UpdateLayout();
    surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(10, 40)));
    surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(230, 150)));
    surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(10, 40)));
    surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(10, 40)));
    surface.Dispatch(new UiFocusLostInput());
    Console.WriteLine($"Clicks {clicks}; pressed {((ButtonElement)surface.RootElement.Children[0].Children[1]).IsPressed}");
    return clicks == 1 && !((ButtonElement)surface.RootElement.Children[0].Children[1]).IsPressed ? 0 : 1;
}

if (args is ["keyboard-only"])
{
    surface.SetViewport(new(240, 160));
    surface.UpdateLayout();
    surface.Dispatch(new UiKeyInput(Key.Tab, true));
    surface.Dispatch(new UiKeyInput(Key.Tab, false));
    bool focused = ReferenceEquals(surface.FocusedElement?.Widget, button);
    surface.Dispatch(new UiKeyInput(Key.Space, true));
    bool pressed = ((ButtonElement)surface.RootElement.Children[0].Children[1]).IsPressed;
    surface.Dispatch(new UiKeyInput(Key.Space, false));
    Console.WriteLine($"Clicks {clicks}; focused {focused}; pressed during Down {pressed}; pressed after Up {((ButtonElement)surface.RootElement.Children[0].Children[1]).IsPressed}");
    return clicks == 1 && focused && pressed && !((ButtonElement)surface.RootElement.Children[0].Children[1]).IsPressed ? 0 : 1;
}

using VulkanDevice? vulkan = args[0] == "vulkan" ? VulkanDevice.Create() : null;
using WgpuDevice? wgpu = args[0] == "wgpu" ? WgpuDevice.Create() : null;
IGraphicDevice? device = vulkan is not null ? vulkan : wgpu;
using Renderer2D? renderer = device is null ? null : new(device, DrawingCommandRenderers2D.CreateDefault());
foreach (Vector2 viewport in new[] { new Vector2(240, 160), new Vector2(320, 220) })
{
    surface.SetViewport(viewport);
    var canvas = new Canvas2D();
    canvas.Begin();
    surface.Record(canvas);
    DrawList2D list = canvas.End();
    Console.WriteLine($"Viewport {viewport}; root {surface.RootElement.Size}; accent {surface.RootElement.Children[0].Children[1].Children[0].Bounds}");
    if (device is not null && renderer is not null)
    {
        string path = $"ui-{(int)viewport.X}x{(int)viewport.Y}.ppm";
        await RenderAsync(device, renderer, list, (uint)viewport.X, (uint)viewport.Y, path);
        Console.WriteLine($"Saved {path}");
    }
}

return 0;

static async Task RenderAsync(IGraphicDevice device, Renderer2D renderer, DrawList2D list, uint width, uint height, string path)
{
    using IGraphicsTexture target = device.CreateTexture(new() { Width = width, Height = height, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });
    using IGraphicsTextureView view = target.CreateView();
    using PreparedDraw2D prepared = await renderer.PrepareAsync(list, new() { View = view, LoadOp = AttachmentLoadOp.Clear, ClearColor = new(0.04f, 0.04f, 0.06f, 1) });
    uint alignment = device.GetTextureCopyLayout(target.Format).BytesPerRowAlignment;
    uint pitch = (((width * 4) + alignment - 1) / alignment) * alignment;
    using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * height, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
    using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
    var colorScope = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite);
    var copyRead = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
    var copyWrite = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
    commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = colorScope });
    prepared.Record(commands);
    commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = colorScope, After = copyRead });
    commands.CopyTextureToBuffer(new() { Texture = target, Width = width, Height = height }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = height });
    commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = copyWrite, After = new(PipelineStage.Host, ResourceAccess.HostRead) });
    commands.Finish();
    using IGraphicsSubmission submission = device.Queue.Submit([commands]);
    await submission.WaitAsync();
    await readback.MapAsync();
    byte[] bytes = new byte[checked((int)readback.Count)];
    readback.CopyTo(bytes);
    readback.Unmap();

    // GPU work is complete before command buffers, prepared batches, views and textures are returned.
    using FileStream output = File.Create(path);
    await output.WriteAsync(Encoding.ASCII.GetBytes($"P6\n{width} {height}\n255\n"));
    byte[] rgb = new byte[checked((int)(width * height * 3))];
    for (uint y = 0; y < height; y++)
    {
        for (uint x = 0; x < width; x++)
        {
            bytes.AsSpan(checked((int)((y * pitch) + (x * 4))), 3).CopyTo(rgb.AsSpan(checked((int)(((y * width) + x) * 3)), 3));
        }
    }

    await output.WriteAsync(rgb);
}
```

## NativeHost

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Wgpu;
using Lumyte.Input;
using Lumyte.Input.Abstractions;
using Lumyte.Platform.Abstractions;
using Lumyte.Platform.Linux;
using Lumyte.Platform.Windows;
using Lumyte.UI.Automation;
using Lumyte.UI.SampleSupport;
using Lumyte.Windowing.Abstractions;

namespace Lumyte.UI.Sample;

internal static class NativeHost
{
    internal static int Run(bool automate = false)
    {
        int result = 1;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                RunCore(automate);
                result = 0;
            }
            catch (Exception error)
            {
                failure = error;
            }
        });
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
        {
            thread.SetApartmentState(ApartmentState.STA);
        }

        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            Console.Error.WriteLine(failure);
        }

        return result;
    }

    private static void RunCore(bool automate)
    {
        using IPlatform platform = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763) ? new WindowsPlatform() : OperatingSystem.IsLinux() ? new LinuxPlatform() : throw new PlatformNotSupportedException();
        using IWindow window = platform.CreateWindow(new() { Title = "Lumyte UI — click or Tab / Space", ClientSize = new(480, 320) });
        using IInputSource source = platform.CreateInputSource();
        var map = (IWindowInputSource)source;
        using var input = new InputSystem([source]);
        int clicks = 0;
        using UiSurface ui = UiAutomationExercise.CreateSurface(() => window.SetTitle($"Clicks: {++clicks}"));
        var router = new UiHostInputRouter(map, map);
        router.Attach(window, ui);
        if (!map.TryGetInputWindowId(window.Id, out InputWindowId origin))
        {
            throw new InvalidOperationException("The native window has no acquisition identity.");
        }

        var pending = new Queue<InputRecord>();
        input.Recorded += pending.Enqueue;
        window.Show();
        platform.PumpEvents();
        using IDisposable retained = window.RetainNativeTarget();
        using var device = WgpuDevice.Create();
        Ahjo.Wgpu.SurfaceSource native = window switch
        {
            WindowsWindow target when OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763) => Ahjo.Wgpu.SurfaceSource.WindowsHwnd(target.HInstance, target.Hwnd),
            LinuxWindow target when OperatingSystem.IsLinux() => Ahjo.Wgpu.SurfaceSource.XlibWindow(target.XDisplay, target.XWindow),
            _ => throw new PlatformNotSupportedException(),
        };
        using IGraphicsSurface graphics = device.CreateSurface(native);
        using var presenter = new UiHostPresenter(device);
        IGraphicsSwapchain? swapchain = null;
        try
        {
            if (automate)
            {
                ui.SetViewport(window.State.ClientSize);
                var host = new UiSampleAutomationHost(ui, _ =>
                {
                    platform.PumpEvents();
                    ui.SetViewport(window.State.ClientSize);
                    ui.UpdateLayout();
                    var canvas = new Canvas2D();
                    canvas.Begin();
                    UiHostDrawing.Record(canvas, window, ui);
                    SwapchainDesc configuration = UiHostPresenter.Configuration(graphics, window.State.PixelSize.Width, window.State.PixelSize.Height);
                    swapchain ??= graphics.CreateSwapchain(configuration);
                    presenter.DrawAsync(swapchain, canvas.End()).GetAwaiter().GetResult();
                    return ValueTask.CompletedTask;
                });
                try
                {
                    var screenshot = new UiSampleScreenshotHost(host, token => UiSampleScreenshot.CaptureAsync(device, ui, window.State.Scale, token));
                    UiAutomationExercise.RunAsync(screenshot).GetAwaiter().GetResult();
                    var page = new UiAutomationPage(screenshot, new() { Timeout = TimeSpan.FromSeconds(30) });
                    File.WriteAllBytes("ui-native-automation.png", page.ScreenshotAsync().GetAwaiter().GetResult());
                }
                finally
                {
                    host.DisposeAsync().GetAwaiter().GetResult();
                }

                window.Close();
            }

            while (window.State.Lifetime == WindowLifetime.Open)
            {
                platform.PumpEvents();
                if (!UiHostDrawing.Drawable(window.State))
                {
                    router.Reset(origin);

                    input.Update();
                    pending.Clear();
                    Thread.Sleep(10);
                    continue;
                }

                ui.SetViewport(window.State.ClientSize);
                ui.UpdateLayout();
                input.Update();

                // Recorded runs inside InputSystem.Update. Deliver only after that transaction returns.
                while (pending.TryDequeue(out InputRecord record))
                {
                    router.Dispatch(record);
                }

                var canvas = new Canvas2D();
                canvas.Begin();
                UiHostDrawing.Record(canvas, window, ui);
                DrawList2D list = canvas.End();
                SwapchainDesc configuration = UiHostPresenter.Configuration(graphics, window.State.PixelSize.Width, window.State.PixelSize.Height);
                if (swapchain is null)
                {
                    swapchain = graphics.CreateSwapchain(configuration);
                }
                else if (swapchain.Configuration != configuration)
                {
                    swapchain.Reconfigure(configuration);
                }

                presenter.DrawAsync(swapchain, list).GetAwaiter().GetResult();
            }
        }
        catch
        {
            input.StopSource(map);
            throw;
        }
        finally
        {
            router.Detach(ui);
            swapchain?.Dispose();
        }

        graphics.Dispose();
        retained.Dispose();
        platform.PumpEvents();
    }
}
```
