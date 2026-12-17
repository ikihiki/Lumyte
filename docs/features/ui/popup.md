# UI：ポップアップとフォーカス

画面全体を切り替えず、操作した場所の近くに一時的な候補を出します。

部品別の使い方：[Popup](components/popup.md)

**[ブラウザーで実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/ui/browser/index.html?popups)**（WebGPU対応）

青い領域を右クリックします。緑は保存、オレンジはサブメニューです。外側を押して閉じ、元の画面をもう一度操作してみましょう。

表示の基準になる部品をアンカーと呼びます。閉じるときは表示だけでなく、次の入力を受け取る部品も元に戻します。[メニュー](menus.md)では項目ごとの動作を指定します。

## 手元での実行と検証

## 実行環境と操作

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/popup.md#workflow none
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/popup.md#workflow vulkan popup-vulkan.png
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/popup.md#workflow wgpu popup-wgpu.png
```

一つの提示rootへ通常画面・Popup・submenuを合成します。UiPopupAutomationSessionでClick／Enter／submenuを操作し、保存回数3件と終了処理を確認します。内容はusing static ComposeによるComposition、入力は同じUiPopupManagerを通します。専用検証モードのため物理入力を転送しません。

GPUモードは合成したroot targetを実際に描画・readbackし、Popup矩形を切り出したPNGを保存します。PNGは180×100、最初の保存項目は160×32の緑です。GPU処理中の資源を先に解放せず、完了後に提示revisionを通知します。利用中のGPU backendとSlangの実行環境を用意してください。

Browserは既存[Browserサンプル](browser.md)の?popupsで同じ内容を描画します。追加canvas/tabは作りません。

これは専用サンプルです。一般アプリへ組み込む場合は、IUiWindowSourceの合成登録・GPU退役、IUiAutomationHostの物理入力domainの排他、中立待ち・保留・取消清掃をアプリのloopに接続してください。

2026-10-29にnone、Vulkan、wgpuで保存回数3件と終了を確認しました。GPUはMesa lavapipeで実行し、両PNGの180×100寸法、CRC、緑5,120画素が一致しました。実機GPU／Nativeの別Window操作の検証とは区別します。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Lumyte.Input.Abstractions;
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Automation;
using Lumyte.UI.SampleSupport;
using Lumyte.UI.Windowing;
using Lumyte.UI.Windowing.Automation;
using static Lumyte.UI.Compose;

string backend = args.Length > 0 ? args[0] : "none";
if (backend is not ("none" or "vulkan" or "wgpu"))
{
    throw new ArgumentException("Use none, vulkan or wgpu.");
}

using VulkanDevice? vulkan = backend == "vulkan" ? VulkanDevice.Create() : null;
using WgpuDevice? wgpu = backend == "wgpu" ? WgpuDevice.Create() : null;
IGraphicDevice? device = vulkan is not null ? vulkan : wgpu;
Lumyte.UI.Controls.Compose.Definitions.Button anchor = Button(width: 20, height: 20, testId: "owner")[Rectangle(width: 20, height: 20, fill: new SRgba<float>(0, 0, 1, 1))];
using var surface = new UiSurface(Panel()[anchor]);
var origin = new InputWindowId(Guid.NewGuid());
var scope = Guid.NewGuid();
await using var exercise = new UiPopupExercise(surface, surface.RootElement.Children[0], () => new(1, origin, new(400, 300), Vector2.One, true, true, false, scope));
void Frame()
{
    exercise.Advance();
    var canvas = new Canvas2D();
    canvas.Begin();
    exercise.Source.Record(canvas);
    _ = canvas.End();
    exercise.Source.CompleteFrame();
}

for (int i = 0; i < 10; i++)
{
    Frame();
}

exercise.Open();
for (int i = 0; i < 15; i++)
{
    Frame();
}

if (exercise.Current?.State != UiPopupState.Open)
{
    throw new InvalidOperationException("Popup did not open.");
}

using var domain = new SemaphoreSlim(1, 1);
var hosts = new List<UiSampleAutomationHost>();
IUiAutomationHost Factory(UiSurface target)
{
    var host = new UiSampleAutomationHost(
        target,
        token =>
    {
        token.ThrowIfCancellationRequested();
        Frame();
        return ValueTask.CompletedTask;
    },
        inputDomain: domain);
    hosts.Add(host);
    return host;
}

await using (var session = new UiPopupAutomationSession(exercise.Popups, Factory(surface), Factory))
{
    UiAutomationPage popup = session.Popup(exercise.Current.Id);
    await popup.GetByTestId("popup-save").ClickAsync();
    await popup.GetByTestId("popup-save").PressAsync(Key.Enter);
    await popup.Expect(popup.GetByTestId("popup-save")).ToBeFocusedAsync();
    if (device is not null)
    {
        UiWindowId window = exercise.Windows.CaptureWindows().Single(s => s.Role == UiWindowRole.Popup).Id;
        byte[] png = await exercise.CapturePngAsync(device, window, CancellationToken.None);
        string path = args.Length > 1 ? args[1] : "popup-" + backend + ".png";
        await File.WriteAllBytesAsync(path, png);
        Console.WriteLine($"Popup PNG: {path}");
    }

    await popup.GetByTestId("submenu").ClickAsync();
    for (int i = 0; i < 15; i++)
    {
        Frame();
    }

    UiPopupInfo child = (await session.ListPopupsAsync()).Single(p => p.ParentPopupId is not null);
    await session.Popup(child.Id).GetByTestId("child-save").ClickAsync();
    exercise.Current.Close();
    for (int i = 0; i < 15; i++)
    {
        Frame();
    }
}

foreach (UiSampleAutomationHost host in hosts)
{
    await host.DisposeAsync();
}

if (exercise.Clicks != 3)
{
    throw new InvalidOperationException("Unexpected popup click count.");
}

Console.WriteLine("Popup automation passed: owner, submenu, Click, Enter, cleanup; saves=3.");
```
