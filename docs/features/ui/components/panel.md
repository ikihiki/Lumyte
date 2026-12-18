# UI：重ね合わせ（Panel）

背景の上にラベルなどを重ねます。

## 重ね合わせ

`Align.Center()` で文字を中央に置きます。

<!-- lumyte:example id=try-panel kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.WithText(font =>
    Panel(width: 220, height: 72, with: [Align.Center()])[
        Rectangle(fill: new SRgba<float>(0.07f, 0.34f, 0.38f, 1)),
        Text(value: "接続済み", with: [Align.Center()])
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

`width` と `height` で表示領域を変えます。

## 見本の補足

先に背景を置き、同じ領域の中央に文字を配置します。

[背景だけを別の層にする](../components/button.md) — ボタンであれば専用の背景スロットも使えます。

## 状態とイベント

表示を切り替える装飾と常に見せる本文を別々の子にできます。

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
| `isVisible` | true | 表示の有無 |
| `width` | 未指定 | 希望幅 |

## キーボードとアクセシビリティ

読み順に沿って子を宣言します。操作できる子を追加したら、Tab の移動順が意図どおりか確認します。

## 注意点

子を並べるコンテナではありません。意図せず重なる場合は Stack に切り替えます。

## 関連部品

[Rectangle](rectangle.md) ／ [Stack](stack.md) ／ [使い方を組み合わせる](../layout.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI` の Panel 定義](../../../../src/UI/Lumyte.UI.Core/Compose.Panel.cs)
