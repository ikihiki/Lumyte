# UI：折れ線チャート（LineChart）

数値の組を線で結び、推移を比較します。

## 線の太さ

`strokeWidth` で線の太さを変えます。

<!-- lumyte:example id=try-line-chart kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.UI.Charts;
using static Lumyte.UI.Charts.Compose;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

var orders = new ChartSeries("orders", "注文数", new ChartPoint[] {
    new(1, 20), new(2, 8), new(3, 24)
}, new SRgba<float>(0.3f, 0.8f, 0.7f, 1));

return UiPreview.WithText(font =>
    Stack(spacing: 12, with: [Padding.All(16)])[
        Text(value: "注文数：20 → 8 → 24 件", layoutProvider: font),
        LineChart(viewport: new ChartViewport(1, 3, 0, 30),
            series: new[] { orders }, width: 260, height: 96, strokeWidth: 2)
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

`strokeWidth` で折れ線の太さを変えられます。

## 見本の補足

3日間の注文数を表示します。X の単位は日、Y の単位は件です。

[欠測と表示範囲の共有](../charts/line-chart.md) — 欠測区間を挟んだ線や複数系列の比較を試せます。

## 状態とイベント

`viewport` が表示範囲です。複数のチャートに同じ範囲を渡すと数値を比較できます。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `viewport` | 要指定 | 表示範囲 |
| `strokeWidth` | 1 | 線の太さ |

## キーボードとアクセシビリティ

現在、チャート内でのキーによる値の参照には対応していません。数値の要約も表示します。

## 注意点

系列の点は与えた順に結ばれます。欠測をまたぐ場合は別の区間として扱います。

## 関連部品

[DataGrid](data-grid.md) ／ [ProgressBar](progress-bar.md) ／ [使い方を組み合わせる](../charts/line-chart.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Charts` の LineChart 定義](../../../../src/UI/Lumyte.UI.Charts/Compose.LineChart.cs)
