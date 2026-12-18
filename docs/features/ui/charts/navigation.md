# UI：チャートのNavigation（zoom・pan・pinch）

チャートの見たい部分を拡大し、表示範囲を移動する方法を説明します。
ここでの `ChartNavigation` はX/Yの範囲操作です。画面を切り替える[アプリのNavigation](../navigation.md)とは別の機能です。

[入力を再生する実行例](line-chart.md#example-viewport-navigation) ／ [LineChart](../components/line-chart.md) ／ [ScatterChart](../components/scatter-chart.md) ／ [APIの既定値と制約](reference.md#chartnavigationと範囲変更)

## 操作を有効にする

`LineChart` または `ScatterChart` に `navigation` を渡します。
既定はnullなので、指定しなければ従来の読み取り用表示のままです。

```csharp
using Lumyte.UI.Charts;
using static Lumyte.UI.Charts.Compose;

var values = new ChartSeries("values", "Values", new ChartPoint[] {
    new(0, 20), new(1, 50), new(2, 35), new(3, 80)
}, new(0.15f, 0.45f, 0.85f, 1));

return LineChart(
    viewport: new ChartViewport(0, 3, 0, 100),
    series: new[] { values },
    navigation: new ChartNavigation(),
    width: 320, height: 180);
```

アプリのホストが通常のpointer／wheel入力を配送すると、Chart自身が範囲を更新します。
専用のカメラやPlotを利用側で作る必要はありません。上の宣言をアプリのUIツリーへ配置してください。
サイトの[入力再生例](line-chart.md#example-viewport-navigation)はクリックで固定の入力を送る例であり、
ページ内のカードを実タッチパネル対応アプリの代わりにするものではありません。

## 入力ごとの動き

- **マウスのドラッグ**：押下位置から4論理単位を越えるとpanします。captureするため、途中でプロット外へ出ても移動を続け、Upで終了します。
- **ホイール**：Y差分が負なら拡大、正なら縮小します。入力時のポインター下のデータ座標を基準にします。軸・凡例・プロット外のwheelは消費しません。
- **Touchの1本指**：マウスと同様にpanします。
- **Touchの2本指**：接点の距離を広げると拡大、狭めると縮小します。中心の移動はpanとして扱います。
- **指の増減**：現在範囲から基準を取り直すので、2本から1本になっても範囲が飛ばず、残った指でpanを続けられます。
- **Cancel・フォーカス喪失**：Touchの全captureを解除します。既に変更した範囲を初期値へ巻き戻す操作ではありません。

Navigationを有効にしたChartは親ScrollViewよりTouch gestureを優先します。
親のスクロールを使いたい場合はNavigationを省略するか、そのChartの操作を無効にします。
Penのpan、回転gesture、キーによる範囲操作は未対応です。

## X/Yを独立して指定する

`panAxes` と `zoomAxes` は別々の設定です。それぞれ `None`・`X`・`Y`・`Both` を指定し、既定はBothです。

```csharp
// X方向だけを移動・拡大縮小する。
var horizontal = new ChartNavigation(
    panAxes: ChartNavigationAxes.X,
    zoomAxes: ChartNavigationAxes.X);

// ドラッグは無効。ホイールとpinchで両軸を拡大縮小する。
var zoomOnly = new ChartNavigation(
    panAxes: ChartNavigationAxes.None,
    zoomAxes: ChartNavigationAxes.Both);
```

pinchの倍率は2接点の距離比で求め、zoomAxesで選んだ軸だけに適用します。
中心を移動した場合も、panAxesで選んだ軸だけを移動します。
`zoomSensitivity` はホイールの感度で、既定は0.0025です。pinchの距離比には掛けません。
値を大きくすると同じwheel差分で倍率が大きく変わります。正の有限値を指定してください。

## 状態を持つ場所

通常はmounted `LineChartElement`／`ScatterChartElement` が現在のViewportを保持します。
Chartは宣言オブジェクトや渡されたSignalを勝手に書き換えません。

- `onViewportChanged` は操作で実際に範囲が変わった後に届きます。
- Chart以外を更新する再評価や、同じ設定の作り直しでは、操作後の範囲と進行中のgestureを維持します。
- 外部から異なる `viewport` が渡された場合は、その明示範囲を優先します。
- 設定の変更や外部範囲の上書きでは進行中のgestureを終了します。
- 現在範囲はElementの読み取り専用 `Viewport` からも確認できます。描画には次のtree／layout更新で反映します。

初期範囲を同じ値のまま再宣言するだけでは、操作状態のリセットにはなりません。
リセットや共有を利用側で制御したい場合は、次のように操作結果をSignalへ書き戻します。

## 複数のChartを同期し、範囲を戻す

両方へ同じSignalを渡すだけでは、Chart内部の操作結果は自動で共有されません。
両方の `onViewportChanged` を共通Signalへ接続します。

```csharp
using Lumyte.Signals;
using Lumyte.UI.Charts;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Charts.Compose;

var initial = new ChartViewport(0, 3, 0, 100);
var bounds = Signal.Create(initial);
var options = new ChartNavigation();
var values = new ChartSeries("values", "Values", new ChartPoint[] {
    new(0, 20), new(1, 50), new(2, 35), new(3, 80)
}, new(0.15f, 0.45f, 0.85f, 1));

return Wrap(spacing: 12, runSpacing: 12)[
    LineChart(viewport: bounds, series: new[] { values }, navigation: options,
        onViewportChanged: viewport => bounds.Value = viewport,
        width: 320, height: 180),
    ScatterChart(viewport: bounds, series: new[] { values }, navigation: options,
        onViewportChanged: viewport => bounds.Value = viewport,
        width: 320, height: 180)
];
```

上の `bounds` を画面の状態として保持し、リセットボタンのイベントで
`bounds.Value = initial` とすれば、操作結果から初期範囲へ戻せます。
通知をSignalへ書き戻しても、その同じ範囲を受け取ったことだけでgestureを中断しません。
通知は毎フレームではなく、範囲が実際に変わった入力に対して発生します。

マウス／Touch操作開始時は、フォーカスを取得しても親ScrollViewを自動スクロールしません。
これにより、一部だけ見えているチャートでも操作中の座標を維持します。Tabやプログラムからのフォーカス移動は従来どおり表示位置を調整します。

## Inspectionや高度な合成との関係

`inspection` と `navigation` は別の任意設定で、同時に使えます。
Inspectionは観測点のTooltip・クロスヘア・キーでの値確認、Navigationは範囲の変更です。
panやpinchで範囲を変えた際は古い観測点の選択を解除します。
Inspectionの矢印キーやHome／Endは引き続き観測点の移動であり、範囲を移動するキーではありません。

`ChartScale`／`LinePlot`／`ScatterPlot` 自体にはNavigation引数を追加していません。
高度な合成ではアプリ側で共通範囲を管理してください。

範囲はデータの最小・最大へ自動で制限しません。有限かつ正の幅を保てない変更は適用しません。
重なる接点は距離が1論理単位以上になるまで基準を取り直し、追加の接点は既存gestureへ参加させません。
retainedの折れ線は同じ倍率のpanで命令を再利用しますが、zoomで倍率が変わればgeometryを再構築します。
大量点の間引きや性能保証を追加する機能ではありません。

[ChartNavigationの定義](../../../../src/UI/Lumyte.UI.Charts/ChartNavigation.cs) ／ [ChartNavigationAxesの定義](../../../../src/UI/Lumyte.UI.Charts/ChartNavigationAxes.cs) ／ [チャートAPIリファレンス](reference.md)

大量データのpan／zoomには、[仮想データページと間引き](virtual-data.md)を組み合わせられます。

## 操作範囲を制約する

`ChartNavigation(constrainViewport: range => ...)` は、操作で生成された範囲を保存・通知する前に正規化します。
コールバックは副作用を持たず、非nullの `ChartViewport` を返してください。
宣言済みの範囲と同じ結果に戻る場合でも、操作元の内部範囲だけが境界を越えることを防ぎます。
通常の `onViewportChanged` は正規化後に変更があった場合だけ呼ばれます。
