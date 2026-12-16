# UI：8. DesktopとBrowserで起動する

設定画面を作る · 8 / 8

完成した設定画面をページ内でも、Desktop・Browser の標準ホストでも動かします。このページだけで試せます。

**[ブラウザーで完成版を開く](../../../../samples/Lumyte.Documentation.Runner/wwwroot/ui/application-browser/index.html?settings)**（WebGPU 対応）

## 操作と結果

通知と音量を変え、保存すると現在の値が下に表示されます。ページ内では「リセット」、専用画面では再読み込みで初期設定に戻ります。

<!-- lumyte:example id=settings-launch kind=drawing2d -->
```csharp
var settings = new SettingsScreen();
return UiPreview.WithText(settings.Build);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}

foreach (var point in new System.Numerics.Vector2[] { new(30, 25), new(180, 78), new(40, 118) })
{
    example.MovePointer(point);
    example.Click();
    if (example.Record().Count == 0) throw new InvalidOperationException("Missing settings.");
}
if (example.Snapshot.Revision != 3) throw new InvalidOperationException("Expected three settings actions.");
```

## 画面と状態を共有する

このページのプレビューも標準ホストも、次の `SettingsScreen` を一つ作ります。通知・音量・保存結果をフィールドに保持して、`Build` で現在値を読みます。保存先はこの例のメモリーだけです。

<!-- lumyte:declarations -->
```csharp
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Media;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;
using Widget = Lumyte.UI.Compose.Definitions.Widget;

namespace Lumyte.Documentation.Examples;

internal sealed class SettingsScreen
{
    private readonly Signal<bool> notify = Signal.Create(false);
    private readonly Signal<double> volume = Signal.Create(65d);
    private readonly Signal<string> saved = Signal.Create("未保存");

    internal Widget Build(UiArgument<ITextLayoutProvider?> font) =>
        Stack(spacing: 6, with: [Padding.All(10)])[
            Switch(isOn: notify.Value, onChanged: v => notify.Value = v, height: 30,
                automationName: "通知")[Text(value: "通知", layoutProvider: font)],
            Text(value: $"音量 {volume.Value}%", layoutProvider: font),
            Slider(max: 100, step: 5, width: 240, height: 28, value: volume.Value,
                automationName: "音量", onChanged: v => volume.Value = v),
            Button(width: 128, height: 32, onClick: () =>
                saved.Value = $"保存：通知 {(notify.Value ? "オン" : "オフ")} ／ {volume.Value}%")[
                Button.Background()[Rectangle(fill: new SRgba<float>(0.1f, 0.36f, 0.65f, 1))],
                Text(value: "保存", layoutProvider: font, with: [Align.Center()])],
            Text(value: saved.Value, layoutProvider: font)
        ];

    internal static Func<UiApplicationWindowContext, Widget> CreateRoot(ParleyTextEngine2D engine)
    {
        var settings = new SettingsScreen();
        var font = UiPreview.CreateLabelFont(engine);
        return context => Panel()[
            Rectangle(fill: new SRgba<float>(0.05f, 0.07f, 0.10f, 1)),
            Stack(spacing: 8)[
                settings.Build(font),
                Button(width: 128, height: 36, automationName: "終了", onClick: context.RequestStop)[
                    Button.Background()[Rectangle(fill: new SRgba<float>(0.23f, 0.28f, 0.33f, 1))],
                    Text(value: "終了", layoutProvider: font, with: [Align.Center()])]]
        ];
    }
}
```

`CreateRoot` はウィンドウ用に背景と「終了」ボタンを追加します。プレビューで使う `Build` は保存までを担当します。
この例では同梱の小さなフォントを使います。アプリに移す場合は `UiPreview.CreateLabelFont` を[必要な文字を収録したフォント](../styling.md)に置き換えます。文字エンジンはアプリを破棄するまで保持します。

## Desktop で起動する

[開発環境](../../../development.md)を準備したら、リポジトリのルートから実行します。ウィンドウを開ける環境が必要です。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/desktop.md#workflow --settings
```

[Desktop の起動コード](../desktop.md)は `UseDesktop()` を選び、`UseRoot` に設定画面を渡します。通知を切り替え、音量を変更して「保存」を押します。表示が操作と一致したら「終了」を押します。

## Browser で起動する

[完成版を直接開く](../../../../samples/Lumyte.Documentation.Runner/wwwroot/ui/application-browser/index.html?settings)か、次のコマンドで配信します。表示された `Sample:` の URL の末尾に `&settings` を追加します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/application-browser.md#workflow --port 8000
```

[Browser の起動コード](../application-browser.md)は `UseBrowser()` を選び、同じ `CreateRoot` を使います。「終了」を押すと実行が止まり、再読み込みで最初から試せます。

## 学習を続ける

[前へ：確認画面に進む](navigation.md) ／ [全8回の目次](../tutorial.md) ／ [レシピ集へ](../recipes.md)
