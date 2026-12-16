# UI：項目の繰り返し（ItemsRepeater）

項目を同じ形式で繰り返し表示します。

## 項目の表示

`itemTemplate` で各項目の表示を揃えます。

<!-- lumyte:example id=try-items-repeater kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Collections.Compose;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        ItemsRepeater<string>(items: new[] { "朝食", "昼食", "夕食" },
            keySelector: item => item,
            itemTemplate: item => Text(value: item, height: 36, layoutProvider: font))
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## Playground

`orientation` で項目の並ぶ方向を変えられます。

## 見本の補足

行の見た目だけを `itemTemplate` で決めます。

[行に選択状態を持たせる](../components/list-box.md) — キーと選択結果を受け取る処理を足します。

## 状態とイベント

チェック状態などを持たせる場合は、各項目のキーに対応するモデルを渡します。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `items` | 空 | 表示する項目 |
| `orientation` | Vertical | 並べる方向 |
| `itemTemplate` | null | 各項目の表示関数 |

## キーボードとアクセシビリティ

テキストだけなら行ごとにフォーカスを止めず、操作のある子だけを対象にします。

## 注意点

選択管理や大量の固定長行の仮想化には ListBox が便利です。

## 関連部品

[ListBox](list-box.md) ／ [Stack](stack.md) ／ [使い方を組み合わせる](../virtualization.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Collections` の ItemsRepeater 定義](../../../../src/UI/Lumyte.UI.Collections/Compose.ItemsRepeater.cs)
