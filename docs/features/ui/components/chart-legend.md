# UI：チャート凡例（ChartLegend）

系列の色・名前と、線や点の記号を表示します。

## 線と点の記号

`showLines` と `showMarkers` で記号を選びます。項目は幅に応じて折り返します。

<!-- lumyte:example id=look-chart-legend kind=drawing2d -->
```csharp
using Lumyte.UI;
using Lumyte.UI.Charts;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Charts.Compose;

var values = new ChartSeries("samples", "Samples", new ChartPoint[] {
    new(0, 20), new(1, 50), new(2, 35), new(3, 80)
}, new(0.15f, 0.45f, 0.85f, 1));

return UiPreview.WithLabels((light, dark) =>
    ChartLegend(series: new[] { values }, labels: UiArgument<Lumyte.UI.Media.ITextLayoutProvider?>.Constant(dark),
        showLines: true, showMarkers: true, width: 280, height: 64,
        with: [Align.Center()]));
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible chart component.");
}
```

## 状態とイベント

データを変更するイベントは持ちません。表示したい系列をseriesへ渡します。

## Playground

`showLines` と `showMarkers` で記号を選びます。項目は幅に応じて折り返します。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `series` | 空 | 名前と色を表示する系列 |
| `labels` | null（使用時は必須） | 借用するITextLayoutProvider |
| `showLines` | true | 線の記号 |
| `showMarkers` | true | 点の記号 |

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | チャート専用のThemeKeyなし。 |
| 継承と適用範囲 | 内部の軸・凡例・inspectionの文字は、明示されたラベルサービスを使用します。UIの `Typography.Body` や `Style.Text` で自動的に再設定されるText部品ではありません。 |
| 個別指定・制限 | 系列の色・名前、`labels`、`showLines`・`showMarkers`を直接指定します。共通配色は、系列作成時などにテーマの色値を明示的に渡します。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

## キーボードとアクセシビリティ

凡例は非対話の表示です。キー操作や系列の表示切り替えはありません。
値の一覧が必要な場合はTextやDataGridも併置してください。

## 注意点

Scaleの子にはできません。StackやFlexでScaleの外側へ置きます。通常Chartにはlegend: new ChartLegendOptions(labelProvider)で組み込めます。フォントの寿命は利用側が管理します。

## 関連部品

[LineChart](line-chart.md) ／ [ScatterChart](scatter-chart.md) ／ [ChartScale](chart-scale.md) ／ [LinePlot](line-plot.md) ／ [ScatterPlot](scatter-plot.md)

[チャートAPIの詳細](../charts/reference.md) ／ [使い方ガイド](../charts/line-chart.md) ／ [部品一覧](../components.md)

[宣言](../../../../src/UI/Lumyte.UI.Charts/Compose.ChartLegend.cs)
