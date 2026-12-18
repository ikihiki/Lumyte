# UI：コンボボックス（ComboBox）

候補を開いて一つの項目を選びます。

## Playground

`selectedKey` で表示する都市を選べます。

## 基本の使い方

`ComboBox<string>` に `items`、`keySelector`、`popupHost` を指定し、`Item`、`SelectedItem`、`Empty` の表示を分けます。候補を常に出す構成は [ListBox](../collections.md#example-try-list-box) で試せます。

[実装と検証手順](../collections.md)。

## バリエーションを試す

[一覧から選ぶ例](../collections.md#example-try-list-box)では、候補を選ぶと選択先が変わります。同じ項目を ComboBox にするときは、選択キーを保持したまま候補の表示だけを閉じるようにします。ポップアップを開くにはホストが必要です。

## 状態とイベント

`onSelectionChanged` をモデルに戻し、`selectedKey` に同じキーを渡します。

## テーマ・スタイルのリファレンス

`ComboBoxStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。個別指定は `style: new ComboBoxStyle { ... }` です。nullのプロパティは継承し、部品の `style:` が最後に重なります。

| プロパティ | 型・制約 | 未指定時の標準解決値 | 役割・適用先 |
| --- | --- | --- | --- |
| `Background` | `SRgba<float>?`、各成分0〜1 | `Colors.Surface` | 標準背景の色 |
| `BackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `Background` を供給する参照。解決後は同じ制約を適用 |
| `HoverBackground` | `SRgba<float>?`、各成分0〜1 | `Colors.DisabledSurface` | ホバー時の背景色 |
| `HoverBackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `HoverBackground` を供給する参照。解決後は同じ制約を適用 |
| `DisabledBackground` | `SRgba<float>?`、各成分0〜1 | `Colors.DisabledSurface` | 無効時の背景色 |
| `DisabledBackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `DisabledBackground` を供給する参照。解決後は同じ制約を適用 |
| `CornerRadius` | `float?`、有限・0以上 | `4` | 標準描画の角丸半径（論理単位） |
| `CornerRadiusToken` | `ThemeToken<float>?` | `null`（参照指定なし） | `CornerRadius` を供給する参照。解決後は同じ制約を適用 |

閉じた選択表示の背景に適用します。候補項目の局所設定は `itemStyle: CollectionItemStyle` です。selectedItemTemplate／emptyTemplateはその上に描画されます。候補の別Surfaceへはpopup hostがTheme／Styleを供給する必要があります。

[テーマの定義と優先順位](../styling/theme.md) ／ [部品別対応一覧](../styling/reference.md)

表の値は未指定のまま解決した場合のフォールバックです。Styleオブジェクトの初期値は各項目とも `null`（継承）で、明示した0・透明色は継承ではありません。部品Styleはテーマ → 外側Style → 内側Style → 個別指定の順に重ねます。

### 候補項目のスタイル

登録キー：`CollectionItemStyle.ThemeKey`。個別指定：`itemStyle: new CollectionItemStyle { ... }`。候補内の標準項目描画に適用します。

| プロパティ | 型・制約 | 未指定時の標準解決値 | 役割・適用先 |
| --- | --- | --- | --- |
| `GlyphColor` | `SRgba<float>?`、各成分0〜1 | `Colors.OnSurface` | 展開記号の色 |
| `GlyphColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `GlyphColor` を供給する参照。解決後は同じ制約を適用 |
| `DisabledGlyphColor` | `SRgba<float>?`、各成分0〜1 | `Colors.OnDisabledSurface` | 無効時の展開記号の色 |
| `DisabledGlyphColorToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `DisabledGlyphColor` を供給する参照。解決後は同じ制約を適用 |
| `Background` | `SRgba<float>?`、各成分0〜1 | `PrimaryのRGB・α0（透明）` | 標準背景の色 |
| `BackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `Background` を供給する参照。解決後は同じ制約を適用 |
| `SelectedBackground` | `SRgba<float>?`、各成分0〜1 | `PrimaryのRGB・α0.2` | 選択時の背景色 |
| `SelectedBackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `SelectedBackground` を供給する参照。解決後は同じ制約を適用 |
| `HoverBackground` | `SRgba<float>?`、各成分0〜1 | `PrimaryのRGB・α0.1` | ホバー時の背景色 |
| `HoverBackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `HoverBackground` を供給する参照。解決後は同じ制約を適用 |
| `DisabledBackground` | `SRgba<float>?`、各成分0〜1 | `PrimaryのRGB・α0（透明）` | 無効時の背景色 |
| `DisabledBackgroundToken` | `ThemeToken<SRgba<float>>?` | `null`（参照指定なし） | `DisabledBackground` を供給する参照。解決後は同じ制約を適用 |

同じ項目の固定値とToken参照を同じStyleへ指定した場合は固定値が優先されます。内側Styleの参照は外側の固定値を置き換えます。[トークンの定義と解決](../styling/theme.md#型付きテーマトークン)を参照してください。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `popupHost` | null | 必須の候補表示ホスト |
| `popupSize` | 200 × 160 | 候補領域 |
| `height` | 32 | 閉じた状態の高さ |

## キーボードとアクセシビリティ

何を選ぶ欄なのかを未選択時にも示します。候補を閉じた後のフォーカスも確認します。

## 注意点

自由入力用ではありません。個別の UiSurface だけでは候補を開けません。

## 関連項目

[ListBox](list-box.md) ／ [TextBox](text-box.md) ／ [使い方を組み合わせる](../collections.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Collections` の ComboBox 定義](../../../../src/UI/Lumyte.UI.Collections/Compose.ComboBox.cs)
