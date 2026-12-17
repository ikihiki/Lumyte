# UI：5. 音量を調整する

設定画面を作る · 5 / 9

一緒に変わる数字とつまみは状態を共有し、独立して変わる通知と音量は分けます。

## 操作と結果

通知をオンにしてスライダーの右端を押します。通知はオンのまま、数値が 100% になります。

<!-- lumyte:example id=settings-inputs kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var notify = Signal.Create(false);
var alert = Signal.Create(65d);
return UiPreview.WithText(font =>
    Stack(spacing: 6, with: [Padding.All(10)])[
        Text(value: notify.Value ? "設定" : "設定（消音中）", height: 22, layoutProvider: font),
        Switch(isOn: notify.Value, onChanged: v => notify.Value = v,
            height: 26, width: 208, automationName: "通知")[
            Text(value: notify.Value ? "通知：オン" : "通知：オフ", layoutProvider: font)],
        Stack(orientation: UiOrientation.Horizontal, spacing: 8)[
            Text(value: $"通知音 {alert.Value}%", width: 124, layoutProvider: font),
            Slider(max: 100, step: 5, width: 156, height: 26, value: alert.Value,
                automationName: "通知音", onChanged: v => alert.Value = v)]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
foreach (var point in new System.Numerics.Vector2[] { new(30, 51), new(294, 83) })
{
    example.MovePointer(point);
    example.Click();
    if (example.Record().Count == 0) throw new InvalidOperationException("Missing drawing after input.");
}
if (example.Snapshot.Revision != 2) throw new InvalidOperationException("Not all controls responded.");
```

## コードの読み方

前回の固定値 65 を `Signal.Create(65d)` に置き換えました。`step: 5` で音量を 5 刻みにします。ここでは編集するだけで、保存はまだ行いません。

## チャレンジ：ドラッグ中に何度も保存しないには？

<!-- docs:hint -->

値の変更と、操作を終える瞬間は別のイベントです。

<!-- docs:answer -->

表示は `onChanged`、操作を終えたときの処理は [onCommitted](../numeric.md#example-commit) に分けられます。今回は複数項目をまとめて保存するので、次の回以降で保存ボタンを用意します。

<!-- docs:end -->

## 学習を続ける

[前へ：一つの状態で二か所を変える](state.md) ／ [全9回の目次](../tutorial.md) ／ [次へ：二つの音量を部品化する](reuse.md)
