# UI：チャートAPIリファレンス

`Lumyte.UI.Charts` は任意導入のX/Yチャートパッケージです。
通常は `LineChart` または `ScatterChart` を使い、線と点などを重ねる場合だけ
`ChartScale(...)[...]` とPlotを組み合わせます。

[折れ線の実行例](../components/line-chart.md) ／ [欠測・範囲共有のガイド](line-chart.md) ／ [UI API索引](../api.md)

```csharp
using Lumyte.UI.Charts;
using static Lumyte.UI.Charts.Compose;
```

以下はチャート固有の引数です。寸法・修飾・Signalは[共通の引数](../api.md#共通の引数)も利用できます。
名前付き引数の `viewport` は宣言型の `Viewport` に対応します。

## LineChart

入力順の点を直線で結びます。Xによる自動ソートは行わず、同じXの垂直線や閉じた経路も扱います。
`Y = null` は欠測として線を切り、ゼロや前後をつなぐ線にはしません。

- `viewport`：`ChartViewport`、必須。表示するX/Y範囲。
- `series`：`IReadOnlyList<ChartSeries>`、既定は空。系列キーはChart内で一意。
- `strokeWidth`：`float`、既定1。正の有限値。論理単位の線幅。
- `axes`：`ChartAxes?`、既定null。外側の軸・目盛り・ラベル。
- `legend`：`ChartLegendOptions?`、既定null。系列名と線の記号。
- `inspection`：`ChartInspection?`、既定null。観測点の値表示とキー操作。

プロットの子を受け取りません。mounted `LineChartElement` が表示範囲と選択を管理します。

[宣言](../../../../src/UI/Lumyte.UI.Charts/Compose.LineChart.cs) ／ [Element](../../../../src/UI/Lumyte.UI.Charts/LineChartElement.cs)

## ScatterChart

有限な観測点を独立した円として描き、点同士を結びません。孤立した点も表示します。
引数はLineChartと共通ですが、`strokeWidth` の代わりに `markerSize` を指定します。

- `markerSize`：`float`、既定6。正の有限値。論理単位の直径で、表示範囲を変えても拡大縮小しません。
- `legend` の記号は点になります。
- mounted `ScatterChartElement` が表示範囲と選択を管理します。

[宣言](../../../../src/UI/Lumyte.UI.Charts/Compose.ScatterChart.cs) ／ [Element](../../../../src/UI/Lumyte.UI.Charts/ScatterChartElement.cs)

## ChartScaleとPlot

共通の座標系にPlotを重ねます。子は既存Composeの角括弧で渡し、後の子ほど手前になります。
`children:` や `plots:` 引数ではありません。

```csharp
// range と series は利用側の表示範囲と系列。
var mixed = ChartScale(viewport: range, width: 320, height: 180)[
    LinePlot(series: new[] { series }, strokeWidth: 2),
    ScatterPlot(series: new[] { series }, markerSize: 6)
];
```

- `ChartScale`：`viewport` 必須、`axes` は既定null。全Plotへ同じ範囲と、軸の余白を除く同じ内側領域を渡します。
- `LinePlot`：`series` は既定空、`strokeWidth` は既定1。
- `ScatterPlot`：`series` は既定空、`markerSize` は既定6。
- Plotの直接の親は `ChartScale` である必要があります。ScaleはPlot以外の子を受け取りません。
- この入口では利用側が範囲を管理します。Scaleに `legend` や `inspection` 引数はありません。
- 線幅・マーカーの端は内側領域でクリップします。中心が範囲外でも、図形の端が領域内へ重なる場合は描画します。

[Scale](../../../../src/UI/Lumyte.UI.Charts/Compose.ChartScale.cs) ／ [LinePlot](../../../../src/UI/Lumyte.UI.Charts/Compose.LinePlot.cs) ／ [ScatterPlot](../../../../src/UI/Lumyte.UI.Charts/Compose.ScatterPlot.cs)

## データと表示範囲

### ChartPointとChartSeries

`ChartPoint(double X, double? Y)` は数値座標です。Xは有限値、Yは有限値またはnullに限ります。
日時に限定されないため、日時を使う場合は共通原点からの経過秒などへ利用側で変換します。

`ChartSeries(string key, string name, IEnumerable<ChartPoint> points, SRgba<float> color)` は入力列をコピーします。
`key` は空白不可、`name` はnull不可、色の各成分は0〜1の有限値です。
`Points` は読み取り専用です。更新には新しい系列を作って `series` を置き換えます。

第5引数に `virtualize: true` を渡すと、昇順Xを検証して範囲索引を構築します。折れ線では[共通仮想ページと間引き](virtual-data.md)を使用します。元データと索引の初期作成はO(N)です。

[ChartPoint](../../../../src/UI/Lumyte.UI.Charts/ChartPoint.cs) ／ [ChartSeries](../../../../src/UI/Lumyte.UI.Charts/ChartSeries.cs)

### ChartViewport

`ChartViewport(double minimumX, double maximumX, double minimumY, double maximumY)` はX/Yそれぞれの表示範囲です。
全て有限値で、各軸の最大値は最小値より大きく、差も有限である必要があります。
Xの最小値は左、Yの最小値は下です。範囲はデータの単位、UI寸法は論理単位で指定します。

Chart同士の内部状態は独立です。共通範囲のSignalを渡すと表示範囲を同期できます。
これは組み込みのpan／zoomではなく、利用側による値の更新です。

[定義](../../../../src/UI/Lumyte.UI.Charts/ChartViewport.cs) ／ [範囲共有の実行例](line-chart.md#2つのチャートで範囲を共有する)

## ChartAxes

`new ChartAxes(labels, intervals: 4, formatX: null, formatY: null, automaticTicks: true)` で軸を有効にします。
`labels` は `Lumyte.UI.Media.ITextLayoutProvider` です。フォントとproviderの寿命は利用側が管理します。

- `intervals`：1〜20、既定4。両軸共通の目標間隔数で、表示数を保証する値ではありません。
- `formatX`／`formatY`：`Func<double, string>?`。既定はInvariantCultureの `G4`。単位・日時の書式を変更できます。
- `automaticTicks`：既定true。1・2・5×10の累乗の間隔を選びます。falseなら等分します。
- 表示範囲自体は拡張しません。極端な範囲で刻みが表現できない場合は両端を使います。
- ラベルの実測幅・高さに応じて余白を取り、同じ軸で間隔が4論理単位未満になるラベルは一部非表示にします。目盛り線は残ります。
- 寸法が足りなければ内側領域がゼロになります。ラベルの回転・改行や対数軸はありません。

`ChartTicks.Create(minimum, maximum, targetIntervals: 4)` は同じ線形目盛りの数値列を返す補助APIです。

[ChartAxes](../../../../src/UI/Lumyte.UI.Charts/ChartAxes.cs) ／ [ChartTicks](../../../../src/UI/Lumyte.UI.Charts/ChartTicks.cs)

## 凡例

通常のChartでは `legend: new ChartLegendOptions(labels)` を指定します。
凡例の高さを先に確保し、残りにプロットを配置します。項目は幅に応じて折り返します。

高度な合成では `ChartLegend` をScaleの外側へStackやFlexで配置します。

- `series`：既定空。表示する系列名と色。
- `labels`：`ITextLayoutProvider?`。宣言上の既定はnullですが、使用時は必須です。
- `showLines`／`showMarkers`：どちらも既定true。記号の表示を選びます。

interface型のprovider変数をFactoryへ渡す場合は、
`labels: UiArgument<ITextLayoutProvider?>.Constant(labelProvider)` と明示できます。
凡例には系列を表示・非表示にする操作はありません。

[ChartLegendOptions](../../../../src/UI/Lumyte.UI.Charts/ChartLegendOptions.cs) ／ [ChartLegend](../../../../src/UI/Lumyte.UI.Charts/Compose.ChartLegend.cs)

## ChartNavigationと範囲変更

[設定・Touch操作・Signal同期の詳しいガイド](navigation.md)を参照してください。

通常Chartの `navigation` は `ChartNavigation?`、既定nullです。指定しない場合は入力を取り込みません。
`new ChartNavigation(panAxes: ChartNavigationAxes.Both, zoomAxes: ChartNavigationAxes.Both, zoomSensitivity: 0.0025)` で有効にします。

- `panAxes`／`zoomAxes`：`None`・`X`・`Y`・`Both`。独立して有効にする軸を選びます。
- `zoomSensitivity`：正の有限な `double`。論理wheel pixelごとの指数倍率です。
- プロット内のマウスドラッグでpanします。押下時にcaptureし、4論理単位を越えてから範囲を変更します。
- ホイールのY差分が負ならzoom-in、正ならzoom-outです。ポインター下のデータ座標を基準にします。
- 軸・凡例・プロット外のwheelは扱いません。Touchの1本指panと2本指pinchも同じ軸マスクを使います。Penとキーによる範囲操作は未対応です。
- オーバーフローやゼロ幅となる範囲は適用しません。倍率の指数は一回の入力で-20〜20に制限します。
- pinchは2接点の距離比で拡大縮小し、中心の移動はpanAxesへ反映します。接点の追加・解放では現在範囲から基準を取り直します。
- 距離1論理単位未満の接点は基準を取り直し、ゼロ距離から無限の倍率を作りません。3本目以降の接点は扱いません。
- Cancel・フォーカス喪失でTouch gestureを終了します。Navigation指定時のTouch gestureは親ScrollViewより優先します。
- `onViewportChanged`：`Action<ChartViewport>?`、既定null。操作で変化した範囲を通知します。
  共通Signalへ書き戻して他Chartと同期できます。異なる外部 `viewport` は操作後の範囲を上書きします。
- `LineChartElement.Viewport`／`ScatterChartElement.Viewport` から現在範囲を参照できます。
  宣言の値とは独立した状態であり、入力後の次のtree／layout更新で描画へ反映します。

ChartScale／Plotへはこの引数を追加していません。高度な合成では利用側が共通範囲を管理します。
既定の読み取り表示とInspectionはそのまま使えます。pan中は古い観測点の選択を解除します。

[ChartNavigation](../../../../src/UI/Lumyte.UI.Charts/ChartNavigation.cs) ／ [軸指定](../../../../src/UI/Lumyte.UI.Charts/ChartNavigationAxes.cs) ／ [入力を再生する例](line-chart.md#表示範囲をzoompanする)

## ChartInspectionと選択状態

通常Chartの `inspection` に `new ChartInspection(labels, hitRadius: 12, format: null)` を指定します。

- `labels`：値表示用の借用provider。null不可。
- `hitRadius`：正の有限な `float`。既定12論理単位以内で、表示範囲内の観測点を探します。
- `format`：`Func<ChartSelection, string>?`。既定はInvariantCultureで系列名とX/Yの `G6`。
- 線上の補間値ではなく入力した観測点を選びます。欠測を飛ばし、同距離では後の系列・点を優先します。
- クリック／タップやTabでフォーカスし、右／下矢印で次、左／上矢印で前、Home／Endで先頭／末尾、Escapeで解除します。
- キー移動は系列の指定順・点の入力順です。範囲外の点は飛ばします。
- 軸・凡例・描画領域外への移動やフォーカス喪失、データ・範囲の変更で選択を解除します。

`LineChartElement.Selection` と `ScatterChartElement.Selection` は `ChartSelection?` の読み取り専用値です。
選択がなければnullです。`ChartSelection` は `SeriesKey`、`SeriesName`、`PointIndex`、`X`、`Y` を持ちます。
`PointIndex` は元の系列の0始まりの点番号です。選択変更の外部通知イベントはありません。

Inspectionを指定しないChartはフォーカスを受け取りません。hoverはcaptureせず、通常のMoveを消費しません。
値表示は別レイヤーで更新します。通常系列の点探索は全点走査、索引化系列はX範囲で絞り込みます。大量点での応答時間保証はありません。
範囲選択・チャート間のカーソル同期は未対応です。

[ChartInspection](../../../../src/UI/Lumyte.UI.Charts/ChartInspection.cs) ／ [ChartSelection](../../../../src/UI/Lumyte.UI.Charts/ChartSelection.cs) ／ [操作できる見本](../components/line-chart.md#観測点の値を表示する)

## 描画とアクセシビリティ

retained描画の折れ線はScene所有Viewportへチャンクで登録し、画面外の描画準備を除外します。
全期間を縮小表示すると全チャンクが可視になります。索引化系列では折れ線LODを有効にできます。末尾だけの差分更新の保証はありません。
詳細は[仮想化と制限](line-chart.md#仮想化と現在の制限)を参照してください。

`automationName` は内容の説明であり、全系列値の読み上げを提供しません。
数値の一覧が必要なら、TextやDataGridを外側へ併置してください。

[パッケージREADME](../../../../src/UI/Lumyte.UI.Charts/README.md) ／ [部品カタログ](../components.md)

## 部品ごとの見本とPlayground

[LineChart](../components/line-chart.md) ／ [ScatterChart](../components/scatter-chart.md) ／ [ChartScale](../components/chart-scale.md) ／ [LinePlot](../components/line-plot.md) ／ [ScatterPlot](../components/scatter-plot.md) ／ [ChartLegend](../components/chart-legend.md)
