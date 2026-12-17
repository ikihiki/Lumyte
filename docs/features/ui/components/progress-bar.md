# UI：進捗バー（ProgressBar）

完了量が分かる処理の進み具合を示します。

## 進捗率

`value` で完了した割合を示します。

<!-- lumyte:example id=look-progress-bar kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    Stack(width: 220, height: 36, spacing: 12,
        with: [Align.Center()])[
        ProgressBar(value: 0.25, width: 220, height: 12),
        ProgressBar(value: 0.75, width: 220, height: 12)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## Playground

`value` で上のバーの長さを変えます。

## テーマ・スタイルのリファレンス

`ProgressBarStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。nullのプロパティは継承し、部品の `style:` が最後に重なります。

| プロパティ | 型・制約 | 既定値 |
| --- | --- | --- |
| `Foreground` | `SRgba<float>?`、各成分0〜1 | `Colors.Primary` |
| `Background` | `SRgba<float>?`、各成分0〜1 | `Colors.DisabledSurface` |
| `CornerRadius` | `float?`、有限・0以上 | `0` |

Track／Fillスロットを明示した部分は標準描画を置き換えます。Valueはテーマでは変更しません。

状態色は無効→pressed→hover→通常の順で選びます。該当する状態プロパティのない部品には、その状態色はありません。

[テーマの定義と優先順位](../styling/theme.md) ／ [部品別対応一覧](../styling/reference.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `value` | 0 | 進捗率 |
| `foreground` | 青系 | 完了部分の色 |

## キーボードとアクセシビリティ

表示専用です。操作が必要なら Button などの入力部品と組み合わせ、意味が伝わる名前を付けます。

## 注意点

総数が0のときは除算せず、未開始や件数不明などを表示します。

## 関連部品

[完了件数を更新する](../media.md#example-try-progress-bar) ／ [BusyIndicator](busy-indicator.md) ／ [Slider](slider.md) ／ [使い方を組み合わせる](../media.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Media` の ProgressBar 定義](../../../../src/UI/Lumyte.UI.Media/Compose.ProgressBar.cs)

<!-- docs:guide-examples -->

## 完了件数を更新する

ボタンで完了数を増やします。4件の後は0件に戻ります。

<!-- lumyte:example id=try-progress-bar kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var count = Signal.Create(1);

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Text(value: $"完了 {count.Value} / 4"),
        ProgressBar(value: count.Value / 4d, width: 240, height: 12),
        Button(width: 128, height: 40, automationName: "次の項目",
            onClick: () => count.Value = (count.Value + 1) % 5)[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.10f, 0.36f, 0.65f, 1))],
            Text(value: "次の項目", with: [Align.Center()])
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

[操作可能な数値にする](../components/slider.md) — 処理が決める値と利用者が決める値の違いを確認します。

`value` には件数ではなく、完了数を総数で割った割合を渡します。
