# 色と透明度を選ぶ（ColorPicker）

RGBA各成分を編集し、直線アルファのsRGB色を返す。上部の市松模様プレビューで透明度を確認できる。下の行は赤・緑・青・アルファの順である。

## Playground

## 使用例

以下は宣言を返す例である。入力と描画を行う標準UIホストの構築は省略する。

```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Controls.Compose;

static Widget BuildColorEditor(SRgba<float> color,
    System.Action<SRgba<float>> changed)
{
    return ColorPicker(value: color, onChanged: changed,
        width: 240, height: 144, automationName: "線の色");
}
```

## プロパティ

- `Value` は `SRgba<float>` である。各成分は0〜1の有限値とし、不正値は宣言の準備時に拒否する。アルファを乗算済みの色は渡さない。
- `Step` は0より大きく1以下の有限値で、既定値は `1.0 / 255` である。ユーザー操作にはSliderの格子丸めを用いる。外部から渡した有効色は丸めず採用する。
- `ShowAlpha` の既定値は `true` である。`false` にするとRGBの3行になり、受け取ったアルファは保持する。
- `ChannelStyle` は全行の `SliderStyle` を上書きする。既定の幅は有限制約に合わせ、幅の上限がない場合は240を用いる。

## 状態と通知

採用済みの色は `ColorPickerElement.Value` に保持する。宣言を共有しても画面間で編集状態は共有しない。同じ宣言の再準備では編集中の値を保持し、新しい宣言では `Value` を通知せず採用する。

`OnChanged` は実際に色が変わった後に呼ぶ。`OnCommitted` は各行の操作完了時に呼び、色が変わらなかった完了も通知する。コールバック内で破棄や宣言置換を行った場合、古い行からの完了通知は破棄する。

## キーボードとポインター

各行は通常のSliderである。Tabで移動し、矢印キーで成分を変更する。Home／End、ポインターのキャプチャ、キャンセルの扱いもSliderに従う。行のアクセシビリティ名は `Red`、`Green`、`Blue`、`Alpha` である。

`IsEnabled = false` は子の編集も無効にする。市松模様は表示用であり入力を受けない。HSV編集、スポイト、16進文字列入力、OSの色ダイアログは含まない。

## 関連

- [Slider](slider.md)
- [部品カタログ](../components.md)

## ソース

- `src/UI/Lumyte.UI.Controls/Compose.ColorPicker.cs`
- `src/UI/Lumyte.UI.Controls/ColorPickerElement.cs`

## テーマ・スタイルのリファレンス

ColorPicker専用のStyleとThemeKeyは持たない。子のSliderは継承テーマを解決し、`ChannelStyle` で次の `SliderStyle.ThemeKey` のプロパティを上書きできる。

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
