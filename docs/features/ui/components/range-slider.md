# UI：範囲スライダー（RangeSlider）

価格帯などの下限と上限を選びます。

## 範囲

`value` で下限と上限を指定します。

<!-- lumyte:example id=look-range-slider kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Controls;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.Show(() =>
    RangeSlider(value: new SliderRange(0.2, 0.8), width: 240, height: 32,
        trackColor: new SRgba<float>(0.64f, 0.70f, 0.73f, 1),
        thumbColor: new SRgba<float>(0.03f, 0.49f, 0.45f, 1),
        automationName: "価格帯", with: [Align.Center()]));
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## Playground

`value` で選択範囲の両端を調整できます。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `min` | 0 | 下限 |
| `max` | 1 | 上限 |
| `step` | 0.01 | 刻み幅 |
| `value` | 0 ～ 1 | Lower と Upper の組 |

## キーボードとアクセシビリティ

Space で操作する端を切り替え、軸方向の矢印で調整します。両端の数値を併記します。

## 注意点

下端が上端を超えないように、二つの別の数値ではなく SliderRange を使います。

## 関連部品

[価格帯の両端を更新する](../numeric.md#example-try-range-slider) ／ [Slider](slider.md) ／ [NumericBox](numeric-box.md) ／ [使い方を組み合わせる](../numeric.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の RangeSlider 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.RangeSlider.cs)

<!-- docs:guide-examples -->

## 価格帯の両端を更新する

左と右のつまみの近くを交互にクリックします。

<!-- lumyte:example id=try-range-slider kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI.Controls;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Controls.Compose;
using static Lumyte.UI.Media.Compose;

var price = Signal.Create(new SliderRange(200, 800));

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Text(value: $"{price.Value.Lower} 円 ～ {price.Value.Upper} 円", layoutProvider: font),
        RangeSlider(min: 0, max: 1000, step: 50, value: price.Value,
            onChanged: v => price.Value = v, automationName: "価格帯", width: 256, height: 40)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

[端を一つにする](../components/slider.md) — 下限が固定なら一つの値だけを受け取れます。

`onChanged` は両端の組を渡します。確定時に検索するなら `onCommitted` でその組を使います。
