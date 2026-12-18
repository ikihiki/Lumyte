# UI：グリッド配置（Grid）

項目名と値を複数行で揃えます。

## セルの位置

`Grid.Cell()` で行と列を指定します。

<!-- lumyte:example id=try-grid kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.WithText(font =>
    Grid(columns: new UiGridTrack[] { new(120), new(1, true) },
        rows: new UiGridTrack[] { new(40), new(40) }, with: [Padding.All(16)])[
        Text(value: "アカウント", with: [Grid.Cell()]),
        Text(value: "青木", with: [Grid.Cell(column: 1)]),
        Text(value: "通知", with: [Grid.Cell(row: 1)]),
        Text(value: "オン", with: [Grid.Cell(row: 1, column: 1)])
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

`rowSpacing` で行の間隔を変えます。

## 見本の補足

左を120、右を残り幅にしています。行と列は0から数えます。

[表に行選択を足す](../components/data-grid.md) — レイアウトだけでなく、ヘッダーや行の選択が必要なときの例です。

## 状態とイベント

親が各トラックのサイズを決め、子の `Grid.Cell` が配置先を指定します。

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
| `rowSpacing` | 0 | 行の間隔 |
| `columnSpacing` | 0 | 列の間隔 |

## キーボードとアクセシビリティ

読み順に沿って子を宣言します。操作できる子を追加したら、Tab の移動順が意図どおりか確認します。

## 注意点

表の並べ替えや行の選択が必要な場合は DataGrid を使います。

## 関連部品

[DataGrid](data-grid.md) ／ [Flex](flex.md) ／ [Stack](stack.md) ／ [使い方を組み合わせる](../layout.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI` の Grid 定義](../../../../src/UI/Lumyte.UI.Core/Compose.Grid.cs)
