# UI：スクロール領域（ScrollView）

決まった大きさの枠で長い内容を表示します。

## 表示範囲

`height` で見える範囲を決めます。

<!-- lumyte:example id=look-scroll-view kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

return UiPreview.Show(() =>
    ScrollView(width: 200, height: 80, with: [Align.Center()])[Stack()[
        Rectangle(height: 48, fill: new SRgba<float>(0.03f, 0.49f, 0.45f, 1)),
        Rectangle(height: 48, fill: new SRgba<float>(0.68f, 0.85f, 0.82f, 1))
    ]]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible control.");
}
```

## Playground

`height` で表示領域の高さを変えます。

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
| `orientation` | Vertical | 移動方向 |
| `controller` | null | 共有する位置管理 |

## キーボードとアクセシビリティ

読み順に沿って子を宣言します。操作できる子を追加したら、Tab の移動順が意図どおりか確認します。

## 注意点

複数の子は一つの Stack にまとめます。内容が枠に収まると移動できません。

## 関連部品

[ボタンでスクロール位置を変える](../scroll.md#example-try-scroll-view) ／ [ScrollBar](scroll-bar.md) ／ [Stack](stack.md) ／ [使い方を組み合わせる](../scroll.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI` の ScrollView 定義](../../../../src/UI/Lumyte.UI.Core/Compose.ScrollView.cs)

<!-- docs:guide-examples -->

## ボタンでスクロール位置を変える

上のボタンでスクロール位置を切り替えます。青と緑は同じ中身の異なる部分です。

<!-- lumyte:example id=try-scroll-view kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var scroll = new ScrollController();
return UiPreview.Show(() =>
    Stack(spacing: 10, with: [Padding.All(12)])[
        Button(width: 100, height: 36, automationName: "ページ送り",
            onClick: () => scroll.ScrollTo(scroll.Offset == 0 ? 80 : 0))[
            Rectangle(fill: SRgba<float>.Orange)],
        ScrollView(controller: scroll, width: 200, height: 80)[Stack()[
            Rectangle(height: 80, fill: SRgba<float>.Blue),
            Rectangle(height: 80, fill: SRgba<float>.Green)]]
    ], resource: scroll);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
example.MovePointer(new(33, 24));
example.Click();
if (example.Snapshot.Revision == 0 || example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected the control to handle the click and render.");
}
```

[つまみで操作する](../components/scroll-bar.md) — 同じコントローラーに別の操作手段をつなぎます。

外から移動させるには `ScrollController.ScrollTo` を呼びます。
