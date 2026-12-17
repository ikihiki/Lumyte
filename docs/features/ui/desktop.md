# UI：Desktopアプリケーション

OSのウィンドウで動かす場合は `UseDesktop()` を選びます。灰色のボタンを押すと `RequestStop` が呼ばれ、終了します。ウィンドウの作成にはデスクトップ環境が必要です。同じ操作は[ブラウザー版](application-browser.md)でも試せます。

`--settings` を追加すると、同じホストで[チュートリアルの設定画面](tutorial/launch.md)を起動できます。

## 手元で起動する

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -- --id features/ui/desktop.md#workflow
```

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
using Lumyte.UI;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Application;
using Lumyte.UI.Application.Desktop;
using static Lumyte.UI.Compose;

using var labels = args.Contains("--settings", StringComparer.Ordinal) ? new ParleyTextEngine2D() : null;
UiApplicationBuilder builder = UiApplication.CreateBuilder(args).UseDesktop();
if (labels is not null)
{
    builder.UseRoot(SettingsScreen.CreateRoot(labels));
}
else
{
    builder.UseRoot(context => Button(width: 160, height: 48, testId: "quit", onClick: context.RequestStop)[Rectangle(width: 160, height: 48, fill: new SRgba<float>(0.5f, 0.5f, 0.5f, 1))]);
}
await using UiApplication app = builder.Build();
await app.RunAsync();
```
