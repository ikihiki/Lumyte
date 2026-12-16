# UI：4. 一つの状態で二か所を変える

設定画面を作る · 4 / 9

通知ボタンをスイッチに置き換え、消音中かどうかも同じ状態から表示します。

## 操作と結果

通知をオンにすると「消音中」が消え、オフに戻すと再び現れます。

<!-- lumyte:example id=settings-state kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var notify = Signal.Create(false);
return UiPreview.WithText(font =>
    Stack(spacing: 6, with: [Padding.All(10)])[
        Text(value: "設定", height: 22, layoutProvider: font),
        Switch(isOn: notify.Value, onChanged: v => notify.Value = v,
            height: 26, width: 208, automationName: "通知")[
            Text(value: notify.Value ? "通知：オン" : "通知：オフ", layoutProvider: font)],
        Text(value: notify.Value ? "通知音 65%" : "通知音 65%（消音中）", layoutProvider: font)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
foreach (var point in new System.Numerics.Vector2[] { new(30, 51), new(30, 51) })
{
    example.MovePointer(point);
    example.Click();
    if (example.Record().Count == 0) throw new InvalidOperationException("Missing drawing after input.");
}
if (example.Snapshot.Revision != 2) throw new InvalidOperationException("Not all controls responded.");
```

## コードの読み方

`isOn` と説明の条件が同じ `notify.Value` を読みます。`onChanged` が渡すのは**次の値**です。`onClick` のときと違い、自分では反転しません。

## チャレンジ：消音専用の Signal は必要？

<!-- docs:hint -->

通知がオフなら必ず消音とします。

<!-- docs:answer -->

必要ありません。`!notify.Value` で決まるためです。二つの書き込み先を持つと片方の更新を忘れたときに矛盾します。

<!-- docs:end -->

## 学習を続ける

[前へ：ボタンで通知を切り替える](actions.md) ／ [全9回の目次](../tutorial.md) ／ [次へ：音量を調整する](inputs.md)
