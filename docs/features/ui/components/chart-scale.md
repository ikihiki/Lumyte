# UI：チャート座標系（ChartScale）

複数のPlotへ共通のX/Y座標と描画領域を渡します。

## 線と点の重ね合わせ

角括弧に指定したPlotを順番に重ねます。後のPlotが手前になります。

<!-- lumyte:example id=look-chart-scale kind=drawing2d -->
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
        LinePlot(series: new[] { values }, strokeWidth: 2),
        ScatterPlot(series: new[] { values }, markerSize: 8)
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

利用側が表示範囲を管理します。子Plotは範囲を持たず、Scaleの内側領域に配置されます。

## Playground

角括弧に指定したPlotを順番に重ねます。後のPlotが手前になります。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `viewport` | 要指定 | 全Plotで共有するX/Y範囲 |
| `axes` | null | 軸・目盛り・ラベル |
| `[]の子` | 空 | LinePlot／ScatterPlotのみ |

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | チャート専用のThemeKeyなし。 |
| 継承と適用範囲 | 内部の軸・凡例・inspectionの文字は、明示されたラベルサービスを使用します。UIの `Typography.Body` や `Style.Text` で自動的に再設定されるText部品ではありません。 |
| 個別指定・制限 | `axes: ChartAxes` と配置するPlotの設定を直接指定します。共通配色は、系列作成時などにテーマの色値を明示的に渡します。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

## キーボードとアクセシビリティ

Scale自体に観測点のキー操作はありません。操作付きの通常表示にはLineChart／ScatterChartを使います。
値の一覧が必要な場合はTextやDataGridも併置してください。

## 注意点

子はLinePlotかScatterPlotに限ります。childrenやplotsという引数は使いません。凡例は外側へ配置します。Inspectionは通常Chartだけの機能です。

## 関連部品

[LineChart](line-chart.md) ／ [ScatterChart](scatter-chart.md) ／ [LinePlot](line-plot.md) ／ [ScatterPlot](scatter-plot.md) ／ [ChartLegend](chart-legend.md)

[チャートAPIの詳細](../charts/reference.md) ／ [使い方ガイド](../charts/line-chart.md) ／ [部品一覧](../components.md)

[宣言](../../../../src/UI/Lumyte.UI.Charts/Compose.ChartScale.cs)
