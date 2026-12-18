# UI：散布図（ScatterChart）

観測したX/Yの組を独立した点として表示します。

## 点の大きさ

`markerSize` で点の直径を変えます。点同士は線でつなぎません。

<!-- lumyte:example id=look-scatter-chart kind=drawing2d -->
```csharp
using Lumyte.UI;
using Lumyte.UI.Charts;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Charts.Compose;

var values = new ChartSeries("samples", "Samples", new ChartPoint[] {
    new(0, 20), new(1, 50), new(2, 35), new(3, 80)
}, new(0.15f, 0.45f, 0.85f, 1));

return UiPreview.Show(() =>
    ScatterChart(viewport: new ChartViewport(0, 3, 0, 100),
        series: new[] { values }, markerSize: 8, width: 280, height: 140,
        automationName: "Four observations", with: [Align.Center()]));
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible chart component.");
}
```

## 範囲の操作

`navigation: new ChartNavigation()` でマウスドラッグのpanとホイールzoomを有効にします。
`panAxes`／`zoomAxes`でX/Yを独立指定し、`onViewportChanged`で現在範囲を受け取れます。
[Navigationの使い方と状態管理](../charts/navigation.md) ／ [引数の詳細](../charts/reference.md#chartnavigationと範囲変更)

Touchでは1本指でpan、2本指でpinchできます。片方を離すと残った指でpanを続け、Cancelで全接点を解除します。

## 状態とイベント

表示範囲と選択はScatterChartが管理します。系列・範囲を更新するときは新しい値またはSignalを渡します。

## Playground

Controlsは部品の引数から自動生成されます。`navigation`を有効にすると、
`navigation.panAxes`／`navigation.zoomAxes`で対象軸、`navigation.zoomSensitivity`でホイール感度を変更できます。
変更した設定は見本とC#コードへ反映されます。初期状態はAPIと同じくNavigation無効です。

プレビュー上でドラッグ・ホイール・1本指pan・2本指pinchを試せます。
範囲変更後は`onViewportChanged`の通知をプレビューの下に表示します。
「表示範囲を戻す」はControlsの設定を保ったまま初期範囲へ戻し、
「リセット」は設定と表示を見本の初期状態へ戻します。Touch操作はTouch入力を送れる環境で利用してください。

## 主なプロパティ

| 引数 | 既定値 | 役割 |
| --- | --- | --- |
| `viewport` | 要指定 | 有限なX/Yの表示範囲 |
| `series` | 空 | 観測点の系列 |
| `markerSize` | 6 | 正の有限な直径。論理単位 |
| `axes / legend / inspection` | null | 軸・凡例・観測値の操作 |
| `navigation` | null | ChartNavigationで範囲操作を有効化 |
| `onViewportChanged` | null | 操作後のChartViewportを通知 |

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | チャート専用のThemeKeyなし。 |
| 継承と適用範囲 | 内部の軸・凡例・inspectionの文字は、明示されたラベルサービスを使用します。UIの `Typography.Body` や `Style.Text` で自動的に再設定されるText部品ではありません。 |
| 個別指定・制限 | 系列の `ChartSeries.Color`、`markerSize`、`axes`・`legend`・`inspection` の各設定を直接指定します。共通配色は、系列作成時などにテーマの色値を明示的に渡します。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

## キーボードとアクセシビリティ

InspectionまたはNavigationの指定でフォーカスできます。観測点の矢印・Home・End・Escape操作には `inspection` が必要です。Navigationだけでは範囲のキー操作は提供しません。
値の一覧が必要な場合はTextやDataGridも併置してください。

## 注意点

欠測（Yがnull）の点は描きません。直径は範囲を変えても一定です。日時の数値化と書式は利用側で扱います。

## 関連部品

[LineChart](line-chart.md) ／ [ChartScale](chart-scale.md) ／ [LinePlot](line-plot.md) ／ [ScatterPlot](scatter-plot.md) ／ [ChartLegend](chart-legend.md)

[チャートAPIの詳細](../charts/reference.md) ／ [使い方ガイド](../charts/line-chart.md) ／ [部品一覧](../components.md)

[宣言](../../../../src/UI/Lumyte.UI.Charts/Compose.ScatterChart.cs)
