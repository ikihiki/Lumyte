# UI：9. Desktop と Browser で起動する

設定画面を作る · 9 / 9

同じ画面を二つの環境で動かします。アプリの起動と終了はホストが、設定の編集と確認は前回の画面が担当します。

**[ブラウザーで完成版を開く](../../../../samples/Lumyte.Documentation.Runner/wwwroot/ui/application-browser/index.html?settings)**（WebGPU 対応）

## 操作と結果

通知と音楽を変更し、「確認へ」→「保存」。専用画面では「終了」でアプリを止めます。保存先は実行中のメモリーだけで、再読み込みすると初期値に戻ります。

<!-- lumyte:example id=settings-launch kind=drawing2d -->
```csharp
var settings = new SettingsScreen();
return UiPreview.WithText(settings.Build);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
foreach (var point in new System.Numerics.Vector2[] { new(30, 51), new(250, 115), new(45, 150), new(50, 119) })
{
    example.MovePointer(point);
    example.Click();
    if (example.Record().Count == 0) throw new InvalidOperationException("Missing drawing after input.");
}
if (example.Snapshot.Revision != 4) throw new InvalidOperationException("Not all controls responded.");
```

## コードの読み方

下の `SettingsScreen` は[第8回](navigation.md)と共通です。`UiPreview.WithText` はサイトの実行枠なので、アプリには持ち込みません。

## 画面と状態を共有する

`Build` は編集・確認・取り消しを担当します。`CreateRoot` だけがウィンドウの背景と終了ボタンを足します。

<!-- docs:source -->

<!-- lumyte:declarations -->
```csharp
using System;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using Lumyte.UI.Application;
using Lumyte.UI.Media;
using static Lumyte.UI.Compose;
using Widget = Lumyte.UI.Widget;

namespace Lumyte.Documentation.Examples;

internal sealed class SettingsScreen
{
    private readonly Signal<bool> notify = Signal.Create(false);
    private readonly Signal<double> alert = Signal.Create(65d);
    private readonly Signal<double> music = Signal.Create(30d);
    private readonly Signal<(bool Notify, double Alert, double Music)> saved =
        Signal.Create((Notify: false, Alert: 65d, Music: 30d));
    private readonly Signal<bool> review = Signal.Create(false);

    internal Widget Build(ITextLayoutProvider font)
    {
        var draft = (Notify: notify.Value, Alert: alert.Value, Music: music.Value);
        bool dirty = draft != saved.Value;
        void Cancel() => (notify.Value, alert.Value, music.Value) = saved.Value;
        Widget ActionButton(string caption, Action click, bool enabled = true) =>
            Button(width: 138, height: 32, isEnabled: enabled, onClick: click, automationName: caption)[
                Button.Background()[Rectangle(fill: enabled
                    ? new SRgba<float>(0.06f, 0.41f, 0.46f, 1)
                    : new SRgba<float>(0.22f, 0.25f, 0.3f, 1))],
                Lumyte.UI.Media.UiTextContext.Provide(font, Text(value: caption, with: [Align.Center()]))];

        Widget Volume(string name, Signal<double> level) =>
            Stack(orientation: UiOrientation.Horizontal, spacing: 8)[
                Lumyte.UI.Media.UiTextContext.Provide(font, Text(value: $"{name} {level.Value}%", width: 124)),
                Slider(max: 100, step: 5, width: 156, height: 26, value: level.Value,
                    automationName: name, onChanged: v => level.Value = v)];

        if (review.Value)
        {
            return Stack(spacing: 8, with: [Padding.All(10)])[
                Lumyte.UI.Media.UiTextContext.Provide(font, Text(value: "この内容で保存しますか？")),
                Lumyte.UI.Media.UiTextContext.Provide(font, Text(value: draft.Notify ? "通知：オン" : "通知：オフ")),
                Lumyte.UI.Media.UiTextContext.Provide(font, Text(value: $"通知音 {draft.Alert}% ／ 音楽 {draft.Music}%")),
                Stack(orientation: UiOrientation.Horizontal, spacing: 10)[
                    ActionButton("保存", () => { saved.Value = draft; review.Value = false; }),
                    ActionButton("戻る", () => review.Value = false)]
            ];
        }

        return Stack(spacing: 6, with: [Padding.All(10)])[
            Lumyte.UI.Media.UiTextContext.Provide(font, Text(value: dirty ? "設定：変更あり" : "設定：保存済み", height: 22)),
            Switch(isOn: notify.Value, onChanged: v => notify.Value = v,
                height: 26, width: 208, automationName: "通知")[
                Lumyte.UI.Media.UiTextContext.Provide(font, Text(value: notify.Value ? "通知：オン" : "通知：オフ"))],
            Volume("通知音", alert),
            Volume("音楽", music),
            Stack(orientation: UiOrientation.Horizontal, spacing: 10)[
                ActionButton("確認へ", () => review.Value = true, dirty),
                ActionButton("取り消す", Cancel, dirty)]
        ];
    }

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
                    Lumyte.UI.Media.UiTextContext.Provide(font, Text(value: "終了", with: [Align.Center()]))]]
        ];
    }
}
```

<!-- docs:end -->

この例では同梱の小さなフォントを使います。アプリに移す場合は `UiPreview.CreateLabelFont` を[必要な文字を収録したフォント](../styling.md)に置き換えます。文字エンジンはアプリを破棄するまで保持します。

## Desktop で起動する

[開発環境](../../../development.md)を準備したら、リポジトリのルートから実行します。ウィンドウを開ける環境が必要です。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/desktop.md#workflow --settings
```

[Desktop の起動コード](../desktop.md)は `UseDesktop()` を選び、`UseRoot` に設定画面を渡します。通知を切り替え、音量を変更して「確認へ」→「保存」を押します。表示が操作と一致したら「終了」を押します。

## Browser で起動する

[完成版を直接開く](../../../../samples/Lumyte.Documentation.Runner/wwwroot/ui/application-browser/index.html?settings)か、次のコマンドで配信します。表示された `Sample:` の URL の末尾に `&settings` を追加します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/application-browser.md#workflow --port 8000
```

[Browser の起動コード](../application-browser.md)は `UseBrowser()` を選び、同じ `CreateRoot` を使います。「終了」を押すと実行が止まり、再読み込みで最初から試せます。

## チャレンジ：保存した設定を次の起動でも残すには？

<!-- docs:hint -->

画面を作る処理は何度も呼ばれます。ファイルを読む場所と書く場所を分けます。

<!-- docs:answer -->

起動時に読み込んだ値を初期値とし、確認側の「保存」で書き込みます。このサンプルはファイル操作をせず、画面とホストを分けるところまでを扱います。

<!-- docs:end -->

## 学習を続ける

[前へ：確認してから保存する](navigation.md) ／ [全9回の目次](../tutorial.md) ／ [次へ：商品管理アプリを作る](products.md)
