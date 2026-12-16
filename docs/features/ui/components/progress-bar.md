# UI：進捗バー（ProgressBar）

完了量が分かる処理の進み具合を示します。

## 基本の使い方

ボタンで完了数を増やします。4件の後は0件に戻ります。

<!-- lumyte:example id=try-progress-bar kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

var count = Signal.Create(1);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Text(value: $"完了 {count.Value} / 4", layoutProvider: font),
        ProgressBar(value: count.Value / 4d, width: 240, height: 12),
        Button(width: 128, height: 40, automationName: "次の項目",
            onClick: () => count.Value = (count.Value + 1) % 5)[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.10f, 0.36f, 0.65f, 1))],
            Text(value: "次の項目", layoutProvider: font, with: [Align.Center()])
        ]
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## バリエーションを試す

[操作可能な数値にする](../components/slider.md) — 処理が決める値と利用者が決める値の違いを確認します。

## 状態とイベント

`value` には件数ではなく、完了数を総数で割った割合を渡します。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `value` | 0 | 進捗率 |
| `foreground` | 青系 | 完了部分の色 |

## キーボードとアクセシビリティ

表示専用です。操作が必要なら Button などの入力部品と組み合わせ、意味が伝わる名前を付けます。

## 注意点

総数が0のときは除算せず、未開始や件数不明などを表示します。

## 関連項目

[BusyIndicator](busy-indicator.md) ／ [Slider](slider.md) ／ [使い方を組み合わせる](../media.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Media` の ProgressBar 定義](../../../../src/UI/Lumyte.UI.Media/Compose.ProgressBar.cs)
