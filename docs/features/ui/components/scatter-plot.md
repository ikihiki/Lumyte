# UI：散布図プロット（ScatterPlot）

ChartScale内に、観測した位置の点マーカーを描きます。

## マーカーの直径

`markerSize` で点の直径を変えます。ChartScaleの内側領域に描画します。

<!-- lumyte:example id=look-scatter-plot kind=drawing2d -->
```csharp
using Lumyte.UI;
using Lumyte.UI.Charts;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Charts.Compose;

var values = new ChartSeries("samples", "Samples", new ChartPoint[] {
    new(0, 20), new(1, 50), new(2, 35), new(3, 80)
}, new(0.15f, 0.45f, 0.85f, 1));

return UiPreview.Show(() =>
    ChartScale(viewport: new ChartViewport(0, 3, 0, 100),
        width: 280, height: 140, with: [Align.Center()])[
        ScatterPlot(series: new[] { values }, markerSize: 10)
    ]);
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible chart component.");
}
```

## 状態とイベント

X/Y範囲は親ChartScaleが渡します。LinePlotと重ねても同じ座標になります。

## Playground

`markerSize` で点の直径を変えます。ChartScaleの内側領域に描画します。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `series` | 空 | 描画する系列 |
| `markerSize` | 6 | 正の有限な直径。論理単位 |

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | チャート専用のThemeKeyなし。 |
| 継承と適用範囲 | 内部の軸・凡例・inspectionの文字は、明示されたラベルサービスを使用します。UIの `Typography.Body` や `Style.Text` で自動的に再設定されるText部品ではありません。 |
| 個別指定・制限 | 系列の `ChartSeries.Color` と `markerSize`を直接指定します。共通配色は、系列作成時などにテーマの色値を明示的に渡します。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

## キーボードとアクセシビリティ

Plot自体に観測点のキー操作はありません。操作を付けるときはScatterChartを使います。
値の一覧が必要な場合はTextやDataGridも併置してください。

## 注意点

直接の親はChartScaleが必要です。欠測点は描きません。中心が外側でもマーカーの端が領域へ重なる場合はクリップして描きます。

## 関連部品

[LineChart](line-chart.md) ／ [ScatterChart](scatter-chart.md) ／ [ChartScale](chart-scale.md) ／ [LinePlot](line-plot.md) ／ [ChartLegend](chart-legend.md)

[チャートAPIの詳細](../charts/reference.md) ／ [使い方ガイド](../charts/line-chart.md) ／ [部品一覧](../components.md)

[宣言](../../../../src/UI/Lumyte.UI.Charts/Compose.ScatterPlot.cs)
