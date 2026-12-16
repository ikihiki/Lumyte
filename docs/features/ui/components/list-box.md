# UI：リストボックス（ListBox）

全候補を並べて比較し、一つを選択します。

## 基本の使い方

都道府県を押すと下の選択結果が変わります。

<!-- lumyte:example id=try-list-box kind=drawing2d -->
```csharp
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Collections.Compose;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

var city = Signal.Create<string?>("東京");

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        ListBox<string>(items: new[] { "東京", "大阪", "福岡" }, height: 96,
            keySelector: city => city, selectedKey: city.Value,
            onSelectionChanged: key => city.Value = key,
            itemTemplate: name => Text(value: name, layoutProvider: font, height: 30)),
        Text(value: $"配送先：{city.Value}", layoutProvider: font)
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

[大量の項目を扱う](../virtualization.md) — 1万件を並べる場合に、表示範囲だけを作る方法を試します。

## 状態とイベント

`onSelectionChanged` は選んだ項目のキーを渡します。未選択は `null` として扱います。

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

## 関連項目

[ComboBox](combo-box.md) ／ [ItemsRepeater](items-repeater.md) ／ [使い方を組み合わせる](../collections.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Collections` の ListBox 定義](../../../../src/UI/Lumyte.UI.Collections/Compose.ListBox.cs)
