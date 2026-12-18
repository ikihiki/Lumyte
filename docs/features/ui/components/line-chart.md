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

var orders = new ChartSeries("orders", "注文数", new ChartPoint[] {
    new(1, 20), new(2, 8), new(3, 24)
}, new SRgba<float>(0.3f, 0.8f, 0.7f, 1));

return UiPreview.Show(() =>
    LineChart(viewport: new ChartViewport(1, 3, 0, 30),
        series: new[] { orders }, width: 260, height: 96, strokeWidth: 2,
        automationName: "3日間の注文数：20、8、24件",
        with: [Align.Center()]));
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Expected a visible initial drawing.");
}
```

## 軸と凡例を付ける

`axes` で値の目盛り、`legend` で系列名を表示します。単位はラベルの書式で指定します。
この例のフォントはサイト用ヘルパーが用意し、例の終了時に破棄します。

<!-- lumyte:example id=axes-and-legend kind=drawing2d -->
```csharp
using Lumyte.UI;
using Lumyte.UI.Charts;
using static Lumyte.UI.Charts.Compose;
using static Lumyte.UI.Compose;

var orders = new ChartSeries("orders", "注文数", new ChartPoint[] {
    new(1, 20), new(2, 8), new(3, 24)
}, new(0.3f, 0.8f, 0.7f, 1));

return UiPreview.WithLabels((light, dark) =>
    LineChart(viewport: new ChartViewport(1, 3, 0, 30),
        series: new[] { orders }, width: 300, height: 164,
        axes: new ChartAxes(light!, formatY: value => $"{value:G3}件"),
        legend: new ChartLegendOptions(light!),
        with: [Align.Center()]));
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0)
{
    throw new InvalidOperationException("Axes, series and legend must draw.");
}
```

## 観測点の値を表示する

`inspection` を指定すると、点の値とクロスヘアを表示できます。
この見本では中央の点を押してください。アプリではマウスの接近とキー操作でも選べます。
サイト用の `UiPreview` はクリックを配送するヘルパーで、アプリの全入力経路を再現するものではありません。

<!-- lumyte:example id=inspect-point kind=drawing2d -->
```csharp
using Lumyte.UI;
using Lumyte.UI.Charts;
using static Lumyte.UI.Charts.Compose;

var orders = new ChartSeries("orders", "注文数", new ChartPoint[] {
    new(1, 20), new(2, 15), new(3, 24)
}, new(0.3f, 0.8f, 0.7f, 1));

return UiPreview.WithLabels((light, dark) =>
    LineChart(viewport: new ChartViewport(1, 3, 0, 30),
        series: new[] { orders }, width: 320, height: 180,
        inspection: new ChartInspection(dark!,
            format: point => $"{point.SeriesName}: {point.Y:G3}件")));
```

<!-- lumyte:verify -->
```csharp
int initial = example.Record().Count;
example.MovePointer(new(160, 90));
example.Click();
if (example.Record().Count <= initial)
{
    throw new InvalidOperationException("Clicking an observed point must show its inspection overlay.");
}
```

## 範囲の操作

`navigation: new ChartNavigation()` でマウスドラッグのpanとホイールzoomを有効にします。
`panAxes`／`zoomAxes`でX/Yを独立指定し、`onViewportChanged`で現在範囲を受け取れます。
[Navigationの使い方と状態管理](../charts/navigation.md) ／ [引数の詳細](../charts/reference.md#chartnavigationと範囲変更)

Touchでは1本指でpan、2本指でpinchできます。片方を離すと残った指でpanを続け、Cancelで全接点を解除します。

## 状態とイベント

`viewport` はX/Yの表示範囲です。通常は `LineChart` が状態と内側のPlotを管理します。
更新には新しい系列を渡します。複数Chartの範囲を同期するときは同じSignalを渡します。
選択中の観測値はmounted `LineChartElement.Selection`から参照できます。
選択を外部へ通知するイベントはありません。

## Playground

Controlsは部品の引数から自動生成されます。`navigation`を有効にすると、
`navigation.panAxes`／`navigation.zoomAxes`で対象軸、`navigation.zoomSensitivity`でホイール感度を変更できます。
変更した設定は見本とC#コードへ反映されます。初期状態はAPIと同じくNavigation無効です。

プレビュー上でドラッグ・ホイール・1本指pan・2本指pinchを試せます。
範囲変更後は`onViewportChanged`の通知をプレビューの下に表示します。
「表示範囲を戻す」はControlsの設定を保ったまま初期範囲へ戻し、
「リセット」は設定と表示を見本の初期状態へ戻します。Touch操作はTouch入力を送れる環境で利用してください。

## 主なプロパティ

- `viewport`：必須。有限なX/Y範囲を指定します。
- `series`：既定は空。系列キーはチャート内で一意にします。
- `strokeWidth`：既定は1。正の有限値で、論理単位の線幅です。
- `axes`／`legend`：既定はnull。フォントのレイアウトproviderを渡して有効にします。
- `inspection`：既定はnull。`ChartInspection`の選択距離は既定12論理単位です。
- `navigation`：`ChartNavigation?`、既定null。pan・zoom・Touch pinchの軸を選びます。
- `onViewportChanged`：`Action<ChartViewport>?`、既定null。操作後の範囲を通知します。

## テーマ・スタイルのリファレンス

この部品自身に登録できる専用Styleプロパティはありません。

| 項目 | 対応・適用先 |
| --- | --- |
| テーマ経由の設定 | チャート専用のThemeKeyなし。 |
| 継承と適用範囲 | 内部の軸・凡例・inspectionの文字は、明示されたラベルサービスを使用します。UIの `Typography.Body` や `Style.Text` で自動的に再設定されるText部品ではありません。 |
| 個別指定・制限 | 系列の `ChartSeries.Color`、`strokeWidth`、`axes`・`legend`・`inspection` の各設定を直接指定します。共通配色は、系列作成時などにテーマの色値を明示的に渡します。 |

[テーマとStyleの解決順序](../styling/theme.md) ／ [文字設定の詳細](../styling/typography.md)

## キーボードとアクセシビリティ

`inspection`を指定したChartにはTabやクリックでフォーカスできます。
右／下矢印で次の点、左／上矢印で前の点、Home／Endで先頭／末尾、Escapeで解除します。
移動順は系列順・入力順で、欠測と範囲外を飛ばします。InspectionもNavigationも未指定ならフォーカスを受けません。
`automationName`には内容の要約を付けます。全観測値の読み上げ機能ではないため、
正確な数値の比較が必要なら外側へTextやDataGridを併置してください。

## 注意点

- X/Yは数値です。日時・単位の変換は利用側で行います。
- 点は入力順に結びます。Xでの自動ソートはしません。`Y = null`は線を途切れさせます。
- Inspectionは線上の補間値ではなく、表示範囲内の観測点を選びます。同距離では後の系列・点を優先します。
- 軸・凡例・描画領域外への移動、フォーカス喪失で選択を解除します。
- `axes`は線形軸です。対数軸と範囲選択はありません。zoom／panは `navigation` を指定します。
- 軸ラベルの寸法に応じて内側のプロットが小さくなります。十分な高さと幅を確保してください。

## 関連部品

[DataGrid](data-grid.md) ／ [ProgressBar](progress-bar.md) ／ [使い方を組み合わせる](../charts/line-chart.md) ／ [部品一覧](../components.md)

[APIリファレンス](../api.md) · [`Lumyte.UI.Charts` の LineChart 定義](../../../../src/UI/Lumyte.UI.Charts/Compose.LineChart.cs)

[チャートAPIリファレンス](../charts/reference.md) — 散布図、Scale／Plot、軸・凡例・Inspectionの既定値と制約。

[ScatterChart](scatter-chart.md) ／ [ChartScale](chart-scale.md) ／ [LinePlot](line-plot.md) ／ [ScatterPlot](scatter-plot.md) ／ [ChartLegend](chart-legend.md)
