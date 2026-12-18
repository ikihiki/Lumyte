# UI：縦並び・横並び（Stack）

設定の項目を順番に並べます。

## 間隔

`spacing` で項目の間隔を指定します。

<!-- lumyte:example id=try-stack kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Text(value: "アカウント"),
        Text(value: "通知"),
        Text(value: "プライバシー")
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

`orientation` で並べる方向を選びます。

## 見本の補足

既定は縦です。`orientation: UiOrientation.Horizontal` で横一列に変わります。

[間隔だけを操作で変える](../layout.md) — 外周の余白と要素どうしの間隔を別々に調整します。

## 状態とイベント

項目を増やすと後続が移動します。表示順が変わる場合は子に安定したキーを渡します。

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

幅の分配は Flex、折り返しは Wrap を使います。

## 関連部品

[Flex](flex.md) ／ [Wrap](wrap.md) ／ [Grid](grid.md) ／ [使い方を組み合わせる](../layout.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI` の Stack 定義](../../../../src/UI/Lumyte.UI.Core/Compose.Stack.cs)
