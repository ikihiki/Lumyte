# Windowsウィンドウ

このコードはIDを指定して実行します。必要なOS・native library・接続先がなければ失敗し、別の実装へ切り替えません。

## ウィンドウを開いた後は

[入力を操作名に割り当てる](../input/README.md) ／ [デスクトップアプリを組み立てる](../ui/desktop.md) ／ [診断で状態を確認する](../diagnostics/README.md)

## 実行環境と操作

Windowing 管理実装と Input 本体を参照しない、単一 Native Window のサンプルです。Windows 10 version 1809 以降で実行します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -- --id features/platform/windows.md#workflow
```

`WindowsPlatform` から `IWindow` を直接生成し、表示、メッセージ処理、終了を行います。Graphics と接続するアプリでは `WindowsWindow` から HWND を取得し、GPU / Surface を Window より先に解放します。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
{
    throw new PlatformNotSupportedException("Windows 10 version 1809 or later is required.");
}

var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var owner = new Thread(() =>
{
    try
    {
        global::Lumyte.Platform.Windows.Sample.Program.RunSample();
        completion.SetResult();
    }
    catch (Exception error)
    {
        completion.SetException(error);
    }
});
owner.SetApartmentState(ApartmentState.STA);
owner.Start();
await completion.Task;
owner.Join();
```

## 補助コード 1

<!-- lumyte:declarations -->
```csharp
using System.Runtime.Versioning;
using Lumyte.Windowing.Abstractions;

namespace Lumyte.Platform.Windows.Sample;

internal static class Program
{
    [STAThread]
    internal static void RunSample()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
        {
            Console.WriteLine("This sample requires Windows 10 version 1809 or later.");
            return;
        }

        Run();
    }

    [SupportedOSPlatform("windows10.0.17763")]
    private static void Run()
    {
        using var platform = new WindowsPlatform();
        using IWindow window = platform.CreateWindow(new WindowDescriptor { Title = "Lumyte single window" });
        window.Show();
        platform.PumpEvents();
        while (window.State.Lifetime == WindowLifetime.Open && !platform.IsQuitRequested)
        {
            platform.PumpEvents();
            Thread.Sleep(10);
        }

        if (window.State.Lifetime == WindowLifetime.Open)
        {
            window.Close();
        }

        platform.PumpEvents();
    }
}
```
