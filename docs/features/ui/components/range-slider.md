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

return UiPreview.Show(() =>
    RangeSlider(value: new SliderRange(0.2, 0.8),width: 240,height: 32,        automationName: "価格帯",with: [Align.Center()],style: new Lumyte.UI.Controls.RangeSliderStyle { TrackColor = new SRgba<float>(0.64f, 0.70f, 0.73f, 1), ThumbColor = new SRgba<float>(0.03f, 0.49f, 0.45f, 1) }));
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

## テーマ・スタイルのリファレンス

`RangeSliderStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。個別指定は `style: new RangeSliderStyle { ... }` です。nullのプロパティは継承し、部品の `style:` が最後に重なります。

| プロパティ | 型・制約 | 未指定時の標準解決値 | 役割・適用先 |
| --- | --- | --- | --- |
| `TrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.DisabledSurface` | 通常時のトラック色 |
| `TrackColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `TrackColor` を供給する参照。解決後は同じ制約を適用 |
| `ThumbColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Primary` | 通常時のつまみ色 |
| `ThumbColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `ThumbColor` を供給する参照。解決後は同じ制約を適用 |
| `HoverThumbColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Outline` | ホバー時のつまみ色 |
| `HoverThumbColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `HoverThumbColor` を供給する参照。解決後は同じ制約を適用 |
| `PressedThumbColor` | `SRgba<float>?`、各成分0〜1 | `Colors.Primary` | 押下／ドラッグ時のつまみ色 |
| `PressedThumbColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `PressedThumbColor` を供給する参照。解決後は同じ制約を適用 |
| `DisabledTrackColor` | `SRgba<float>?`、各成分0〜1 | `Colors.DisabledSurface` | 無効時のトラック色 |
| `DisabledTrackColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `DisabledTrackColor` を供給する参照。解決後は同じ制約を適用 |
| `DisabledThumbColor` | `SRgba<float>?`、各成分0〜1 | `Colors.OnDisabledSurface` | 無効時のつまみ色 |
| `DisabledThumbColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `DisabledThumbColor` を供給する参照。解決後は同じ制約を適用 |
| `CornerRadius` | `float?`、有限・0以上 | `0` | 標準描画の角丸半径（論理単位） |
| `CornerRadiusToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `CornerRadius` を供給する参照。解決後は同じ制約を適用 |

Track／Thumbテンプレートを指定した部分は利用者の描画が優先されます。二つのつまみが同じStyleを参照します。

[テーマの定義と優先順位](../styling/theme.md) ／ [部品別対応一覧](../styling/reference.md)

表の値は未指定のまま解決した場合のフォールバックです。Styleオブジェクトの初期値は各項目とも `null`（継承）で、明示した0・透明色は継承ではありません。部品Styleはテーマ → 外側Style → 内側Style → 個別指定の順に重ねます。

同じ項目の固定値とToken参照を同じStyleへ指定した場合は固定値が優先されます。内側Styleの参照は外側の固定値を置き換えます。[トークンの定義と解決](../styling/theme.md#型付きテーマトークン)を参照してください。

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

var price = Signal.Create(new SliderRange(200, 800));

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Text(value: $"{price.Value.Lower} 円 ～ {price.Value.Upper} 円"),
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
