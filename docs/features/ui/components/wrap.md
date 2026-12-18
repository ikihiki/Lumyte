# UI：折り返し配置（Wrap）

タグなどを幅に収まるだけ一行に並べます。

## 折り返し

`runSpacing` で行の間隔を変えます。

<!-- lumyte:example id=try-wrap kind=drawing2d -->
```csharp
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.WithText(font =>
    Wrap(spacing: 12, runSpacing: 16, with: [Padding.All(16)])[
        Text(value: "アカウント"),
        Text(value: "通知"),
        Text(value: "プライバシー"),
        Text(value: "セキュリティ")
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

`runSpacing` で行間を変えます。

## 見本の補足

幅を超えた名前は次の行へ送ります。行の間隔は `runSpacing` です。

[折り返しと値の共有を組み合わせる](../charts/line-chart.md) — 二つのチャートを並べ、範囲を共有したまま配置を変えます。

## 状態とイベント

要素数だけでなく、文字幅や外側の余白によっても折り返し位置が変わります。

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
| `orientation` | Horizontal | 並べる軸 |
| `spacing` | 0 | 項目間の距離 |
| `runSpacing` | 0 | 列や行をまたぐ距離 |

## キーボードとアクセシビリティ

読み順に沿って子を宣言します。操作できる子を追加したら、Tab の移動順が意図どおりか確認します。

## 注意点

各行の列位置は揃いません。列幅を合わせるには Grid を使います。

## 関連部品

[Stack](stack.md) ／ [Grid](grid.md) ／ [使い方を組み合わせる](../layout.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI` の Wrap 定義](../../../../src/UI/Lumyte.UI.Core/Compose.Wrap.cs)
