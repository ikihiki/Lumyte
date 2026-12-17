# UI：スクロールバー（ScrollBar）

表示領域の位置を別の部品から変更します。

## スクロール位置

`controller` で表示位置を共有します。

<!-- lumyte:example id=try-scroll-bar kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using static Lumyte.UI.Compose;

var scroll = new ScrollController();
return UiPreview.Show(() =>
    Grid(columns: new UiGridTrack[] { new(200), new(20) }, height: 144)[
        ScrollView(controller: scroll, with: [Grid.Cell()])[Stack()[
            Rectangle(height: 144, fill: SRgba<float>.Blue),
            Rectangle(height: 144, fill: SRgba<float>.Orange)]],
        ScrollBar(controller: scroll, with: [Grid.Cell(column: 1)])
    ], resource: scroll);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## Playground

`thumbColor` でつまみの色を変えられます。

## 見本の補足

右のバーで上端と下端の間を移動します。

[ボタンから直接移動する](../components/scroll-view.md) — 同じスクロール位置をプログラムから変更できます。

## 状態とイベント

表示枠とバーに同一の `controller` を渡すと、片方からの移動がもう一方にも反映されます。

## テーマ・スタイルのリファレンス

- **テーマ経由の設定**：専用ThemeKeyなし。
- **継承と適用範囲**：本体はテーマ色を自動参照しません。
- **個別指定・制限**：`trackColor`・`thumbColor`・`minimumThumbSize` を直接指定します。テーマ切り替えに連動させる場合も、新しい値を引数へ渡して再構築します。

[テーマとStyleの基本](../styling.md) ／ [部品別対応一覧](../styling/reference.md) ／ [文字設定の全項目](../styling/typography.md)

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `orientation` | Vertical | 移動方向 |
| `lineStep` | 20 | 矢印キーの移動量 |
| `minimumThumbSize` | 16 | つまみの最小長 |

## キーボードとアクセシビリティ

矢印キーで少しずつ、Home / End で端に移動します。

## 注意点

表示枠とバーで移動方向を一致させます。

## 関連部品

[ScrollView](scroll-view.md) ／ [Grid](grid.md) ／ [使い方を組み合わせる](../scroll.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Controls` の ScrollBar 定義](../../../../src/UI/Lumyte.UI.Controls/Compose.ScrollBar.cs)
