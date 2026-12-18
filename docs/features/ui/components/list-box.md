# UI：リストボックス（ListBox）

全候補を並べて比較し、一つを選択します。

## 選択項目

`items` で選択肢を並べます。

<!-- lumyte:example id=look-list-box kind=drawing2d -->
```csharp
using Lumyte.UI;
using Lumyte.UI.Collections;
using static Lumyte.UI.Compose;

return UiPreview.WithLabels((light, dark) =>
    ListBox<string>(items: new[] { "東京", "大阪", "福岡" }, height: 96, width: 120,
        keySelector: city => city, selectedKey: "東京", with: [Align.Center()])[
        ListBoxFactory<string>().Item()[
            (city, list) => Lumyte.UI.Media.UiTextContext.Provide(dark, Text(value: (city == list.SelectedKey ? "> " : "  ") + city,
height: 30))]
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

`selectedKey` で選択する都市を切り替えられます。

## テーマ・スタイルのリファレンス

`CollectionItemStyle.ThemeKey` をThemeまたはUiStyleへ登録できます。個別指定は `itemStyle: new CollectionItemStyle { ... }` です。nullのプロパティは継承し、部品の `itemStyle:` が最後に重なります。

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

ListBoxとTreeViewの標準項目背景・TreeViewの展開記号に適用します。DataGridの内部行はこの背景を描かずDataGridStyleを使います。利用者のitemTemplate自体は変更しません。

[テーマの定義](../styling/theme.md)

表の値は未指定のまま解決した場合のフォールバックです。Styleオブジェクトの初期値は各項目とも `null`（継承）で、明示した0・透明色は継承ではありません。部品Styleはテーマ → 外側Style → 内側Style → 個別指定の順に重ねます。

同じ項目の固定値とToken参照を同じStyleへ指定した場合は固定値が優先されます。内側Styleの参照は外側の固定値を置き換えます。[トークンの定義と解決](../styling/theme.md#型付きテーマトークン)を参照してください。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `items` | 空 | 候補 |
| `selectedKey` | null | 選択キー |
| `keySelector` | null | 一意なキーの取得関数 |

## キーボードとアクセシビリティ

矢印、Home、End で移動できます。表示名が同じでも区別できる説明を付けます。

## 注意点

候補を追加・並べ替えする場合は添字をキーにしません。

## 関連部品

[選んだ都市を表示する](../collections.md#example-try-list-box) ／ [ComboBox](combo-box.md) ／ [ItemsRepeater](items-repeater.md) ／ [使い方を組み合わせる](../collections.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Collections` の ListBox 定義](../../../../src/UI/Lumyte.UI.Collections/Compose.ListBox.cs)

<!-- docs:guide-examples -->

## 選んだ都市を表示する

都道府県を押すと下の選択結果が変わります。

<!-- lumyte:example id=try-list-box kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var city = Signal.Create<string?>("東京");

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        ListBox<string>(items: new[] { "東京", "大阪", "福岡" }, height: 96,
            keySelector: city => city, selectedKey: city.Value,
            onSelectionChanged: key => city.Value = key,
            itemTemplate: name => Text(value: name, height: 30)),
        Text(value: $"配送先：{city.Value}")
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

[大量の項目を扱う](../virtualization.md) — 1万件を並べる場合に、表示範囲だけを作る方法を試します。

`onSelectionChanged` は選んだ項目のキーを渡します。未選択は `null` として扱います。
