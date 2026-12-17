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

- **テーマ経由の設定**：一覧本体の専用ThemeKeyなし。
- **継承と適用範囲**：選択色・罫線・背景を一括指定するテーマ登録はありません。
- **個別指定・制限**：継承する `itemTemplate` で生成する行にText・Button等を配置し、それぞれのテーマ対応を使います。仮想化の有無でテーマキーが増えることはありません。別Surfaceの候補表示はpopup host側のContext供給も確認してください。

[テーマとStyleの基本](../styling.md) ／ [部品別対応一覧](../styling/reference.md) ／ [文字設定の全項目](../styling/typography.md)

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
