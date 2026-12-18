# UI：余白の分配（Flex）

限られた幅を子に分けます。

## 幅の配分

`Flex.Expanded()` で残り幅を割り当てます。

<!-- lumyte:example id=try-flex kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.WithText(font =>
    Flex(orientation: UiOrientation.Horizontal, spacing: 12, with: [Padding.All(16)])[
        Text(value: "アカウント", with: [Flex.Expanded()]),
        Text(value: "青木")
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

`spacing` で項目の間隔を変えます。

## 見本の補足

左の項目名に残り幅を割り当て、右に値を表示します。

[左列を固定幅にする](../components/grid.md) — 二行の値を同じ位置で揃えたときの違いを確認します。

## 状態とイベント

余白は固定部分を引いた後に分配されます。`Flex.Expanded()` は残りを埋め、`Flex.Flexible()` は子の希望サイズも反映します。

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | 本体専用のThemeKeyなし。 |
| 継承と適用範囲 | 配置部品自体にテーマによる背景描画はありません。同一Surface上の子Text・Button等は、親からのTheme／Styleを各自の規則で参照します。 |
| 個別指定・制限 | 余白・枠・配置は `with` とレイアウト引数、背景は子Rectangle等で明示します。Themeスコープを置いてもレイアウト値は自動変更されません。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `orientation` | Vertical | 並べる軸 |
| `spacing` | 0 | 子の間隔 |

## キーボードとアクセシビリティ

読み順に沿って子を宣言します。操作できる子を追加したら、Tab の移動順が意図どおりか確認します。

## 注意点

残りの長さを求めるには、主軸の大きさが定まった親が必要です。

## 関連部品

[Stack](stack.md) ／ [Grid](grid.md) ／ [使い方を組み合わせる](../layout.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI` の Flex 定義](../../../../src/UI/Lumyte.UI.Core/Compose.Flex.cs)
