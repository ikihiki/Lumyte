# UI：項目の繰り返し（ItemsRepeater）

項目を同じ形式で繰り返し表示します。

## 項目の表示

`itemTemplate` で各項目の表示を揃えます。

<!-- lumyte:example id=try-items-repeater kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        ItemsRepeater<string>(items: new[] { "朝食", "昼食", "夕食" },
            keySelector: item => item,
            itemTemplate: item => Text(value: item, height: 36))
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

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | 一覧本体の専用ThemeKeyなし。 |
| 継承と適用範囲 | 選択色・罫線・背景を一括指定するテーマ登録はありません。 |
| 個別指定・制限 | `itemTemplate` で生成する各行にText・Button等を配置し、それぞれのテーマ対応を使います。仮想化の有無でテーマキーが増えることはありません。別Surfaceの候補表示はpopup host側のContext供給も確認してください。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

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
