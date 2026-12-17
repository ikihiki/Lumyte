# UIテーマ：Buttonの外観リファレンス

標準Buttonの設定をテーマへ登録する場合は `ButtonStyle.ThemeKey` を使います。他のチェック部品・Slider等へ同じ設定が自動適用されるわけではありません。

## ButtonStyleの全項目

| 項目 | 型 | 未指定時の規則 |
| --- | --- | --- |
| `Background` | `SRgba<float>?` | `Colors.Primary` |
| `HoverBackground` | `SRgba<float>?` | 解決済みBackground、次にPrimary |
| `PressedBackground` | `SRgba<float>?` | 解決済みBackground、次にPrimary |
| `CornerRadius` | `float?`、論理単位 | 4 |

色は全成分有限・0〜1、角丸は有限・0以上です。nullのプロパティは外側のButtonStyleを引き継ぎ、最終的に上表の規則を使います。

## 状態と色

判定は無効状態、pressed、hover、通常の順です。無効状態の面は `Colors.DisabledSurface` を使い、ButtonStyleのPressed／Hover背景で置き換えません。
枠・focus表示は有効時 `Colors.Outline`、無効時 `Colors.OnDisabledSurface` です。枠線の色・太さをButtonStyleに登録するプロパティはありません。

通常とhover・pressedで別の色を見たい場合は、それぞれを明示します。テーマだけで自動的に明るく／暗くする処理はありません。disabledを除く配色は、同じBackgroundへフォールバックし得ます。

## variantとsizeは直接引数

- `ButtonVariant.Filled`：通常時も面を塗る。
- `Outlined`：通常時は枠。hover・pressedや明示Backgroundでは面を塗る。
- `Text`：通常時は内容のみ。hover・pressedや明示Backgroundでは面を塗る。

`ControlSize.Small`・`Medium`・`Large` は標準レイアウトの内側余白6・10・14を選びます。文字のサイズやTypography.Labelを選ぶ指定ではありません。

## Theme・Style・直接指定

```csharp
using Lumyte.UI.Controls;
using Lumyte.UI.Styling;
using static Lumyte.UI.Compose;

var theme = StandardThemes.Dark.With(ButtonStyle.ThemeKey,
    new ButtonStyle { CornerRadius = 8 });
var section = new UiStyle().With(ButtonStyle.ThemeKey,
    new ButtonStyle { HoverBackground = new(0.2f, 0.5f, 0.8f, 1) });
var button = Theme(theme)[Style(section)[
    Button(style: new ButtonStyle { CornerRadius = 2 })[
        Text(value: "保存")]
]];
```

この例の角丸は2、hover色はsection、その他はThemeと標準の規則を使います。Textの文字設定は同じ部分木のStyle.Text／Typography.Bodyから解決されます。ButtonStyleは文字の色や大きさを所有しません。

## Backgroundスロットの境界

`Button.Background()[...]` を明示すると、標準の背景・枠・focus枠の描画を置き換えます。空のスロットも「明示した」状態なので標準描画は復活しません。
標準背景がない場合は標準のsize由来の内側余白も適用されません。必要な余白を `with` や子の配置で指定します。

標準の入力認識・focus・押下状態は維持します。独自背景の描画側でその状態を表現する責務は利用側にあります。ThemeKeyの値を置くだけで、その独自背景へ塗りが伝わるわけではありません。

[Button見本](../components/button.md) ／ [優先順位を比較する](scopes.md) ／ [色トークン](theme.md) ／ [全部品の対応](reference.md)
