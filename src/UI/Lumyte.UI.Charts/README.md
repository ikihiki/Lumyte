# Lumyte.UI.Charts

使い方と対話サンプルは[チャートの利用ガイド](../../../docs/features/ui/charts/line-chart.md)を参照してください。

任意の汎用 X/Y 折れ線・散布図パッケージ。UI core にチャートやデータ取得の依存を追加しない。

```csharp
using Lumyte.UI.Charts;
using static Lumyte.UI.Charts.Compose;

var series = new ChartSeries("curve", "Curve", new ChartPoint[] {
    new(-2.5, 20), new(0, 40), new(1, null), new(3, 70)
}, new(0.2f, 0.6f, 1, 1));
var chart = LineChart(
    viewport: new ChartViewport(-5, 5, 0, 100),
    series: new[] { series }, width: 300, height: 160,
    automationName: "Curve over X from -5 to 5");
```

- `ChartPoint` は double の X と nullable double の Y を持つ。X は有限値、Y は有限値か null とする。null の両側を線で結ばず、単独点は描かない。
- `ChartSeries` は入力列をコピーし、入力順に点を結ぶ。X の単調増加や一意性を要求せず、降順、垂直線、閉じた経路を扱う。自動ソートはしない。
- `ChartViewport` は `MinimumX` / `MaximumX` / `MinimumY` / `MaximumY` を持つ不変値。両軸に有限かつ正の幅を要求する。座標の単位は利用側が決める。
- 両軸は独立した線形スケール。X の最小値は左、Y の最小値は下へ対応し、描画時にだけ Y を画面座標へ反転する。
- 系列キーはチャート内で ordinal 一意とする。系列リストも宣言への代入時にコピーする。元の配列の変更は表示へ反映しない。
- `viewport` と `series` は通常の Signal 引数に対応する。接続 thread でモデルを更新し、標準 host または `UiSurface.UpdateLayout` で適用する。独自 timer やデータ取得は持たない。
- `LineChartGeometry.Build` は X/Y 境界でクリップした正規化済み中心線を返す。UI描画は線幅半分の余白で中心線をクリップし、bodyの矩形でstrokeを切り取る。中心線が範囲外でも、線幅が内側へ重なる部分は通常・retained・数値fallbackのどの経路でも表示する。画面外の端点を境界へ単純に押し付けない。射影と傾きが有限 double で表せないデータは公開前に拒否する。
- 既定サイズは 320 × 160 論理単位。寸法・box modifier・Wrap・Grid は既存 UI の契約を使う。通常のChartはScaleとPlotを内部に持ち、外部の子やplot引数は受け取らない。focusやactivationは公開しない。
- 各 mounted Element が配置時に線分を生成する。Record はコピー済み geometry のみを読み、retained scene は未変更のローカル描画を再利用する。

## 時系列も利用側で X/Y へ変換する

チャートの API に DateTimeOffset、時間単位、タイムゾーンは持ち込まない。例えば時間軸は、利用側で共通の原点からの秒数へ変換できる。

```csharp
var origin = DateTimeOffset.UnixEpoch;
var timestamp = origin.AddSeconds(30);
var point = new ChartPoint((timestamp - origin).TotalSeconds, 42);
// X=30、Y=42。表示ラベルの日時変換も利用側が担当する。
```

大きな絶対座標を使う場合は double 自体の精度にも注意する。チャートは失われた精度を復元しない。

## 現在の範囲

これは折れ線の描画基盤であり、完成したダッシュボード製品ではない。任意の`ChartAxes`で1・2・5刻みの軸・目盛り・ラベルを表示できる。ラベル寸法から余白を確保し、密なラベルは間引く。`legend: new ChartLegendOptions(labelProvider)`で凡例を組み込める。範囲選択、対数軸、読み上げ用の系列値、画像 export、ネットワーク取得は含まない。

全観測を検査し、表示線分数に比例した記録を作る。retained scene 経路は Scene 所有 Viewport に接続し、256 線分単位の描画と stroke 込みの Bounds を登録する。同じ X/Y 倍率での pan はカメラだけを変更し、ノード・描画命令を再利用する。倍率・サイズ・系列・stroke の変更は全チャンクを再構築する。通常系列の配置時の全点走査、末尾更新のみの差分化は最適化していない。昇順Xの索引化系列では、下記の仮想データページと間引きを明示的に有効にできる。通常 Record／opaque 経路は従来のクリッピングを使う。大規模・高頻度データの性能保証はなく、呼び出し側が保持量を制限する。GPU と各 platform の画素検証は CPU テストとは別に必要となる。

[統一Runnerの実行入口](../../../samples/Lumyte.Documentation.Runner/README.md)も、利用ガイドのMarkdownから生成した同じ3つの検証シナリオを実行する。

極端な有限座標で境界との交点を失わないよう、必要な線分だけ厳密な整数比でクリップする。
チャンクのローカル座標や配置がfloatの範囲または軸ごとの精度条件を満たさない場合は、Viewport内へクリップした有限の描画記録へ切り替える。
この経路ではpan時にも再クリップする。通常のチャンクのカメラ移動・命令再利用は変わらない。

## ScaleとPlotの合成

通常は`LineChart(...)`または`ScatterChart(...)`へデータと表示範囲を渡す。
線と点の重ね合わせだけ、`ChartScale(viewport: range)[LinePlot(...), ScatterPlot(...)]`を使う。
子は同じ内側領域へ指定順に重なり、後の子が手前になる。`children:`引数は持たない。
PlotはScaleの直接の子に限り、範囲の状態は持たない。

`axes: new ChartAxes(labelProvider)`は既存`ITextLayoutProvider`で数値ラベルを作る。
`intervals`は目標間隔数。等分したい場合は`automaticTicks: false`を指定する。
`ChartLegend`は単独でも利用でき、名前と線／点の記号を幅に応じて折り返す。
凡例による系列表示切替は未実装。
軸は固定し、内側のPlotだけをScene所有Viewportへ接続する。既定は軸なし。
散布図のマーカー直径は`markerSize`（論理単位）。欠測を除き、孤立点も表示する。
散布図は256点単位で可視マーカーを記録する。変更なしの記録は再利用するが、
pan・サイズ・データ・マーカー寸法の変更では再構築する。全点走査や密度集約は最適化していない。

## 観測点の確認

`LineChart`／`ScatterChart`の`inspection: new ChartInspection(labelProvider)`で、
hover値表示・クロスヘア・クリック／Tabフォーカス・矢印キーの点移動を有効にする。
Home／Endは先頭／末尾、Escapeは解除。欠測と範囲外の点は飛ばす。
既定は無効なので、既存の非フォーカス型の表示を維持する。

対象は観測点そのものであり、線分の補間値ではない。探索距離は既定12論理単位。
ポインターcaptureや通常Moveの消費を行わず、表示レイヤーだけを更新する。
選択状態はChartのElementが持ち、`Selection`でデータ座標と入力点番号を取得できる。
通常系列の探索は全点走査。索引化系列では可視範囲とhover付近のX範囲を検索する。Scale単独の合成、2D空間インデックス、チャート間のカーソル同期は未対応。

## 任意の範囲操作

`navigation: new ChartNavigation()` をLineChart／ScatterChartへ指定すると、マウスdragのpanと
ポインター位置を基準にしたwheel zoomを有効にする。`panAxes`／`zoomAxes` はそれぞれNone・X・Y・Both。
wheelのY差分が負ならzoom-in、正ならzoom-out。dragは4論理単位を越えてから範囲を変更する。
具体的Chartが現在のViewportを保持し、異なる外部viewportはその範囲を上書きする。
無関係な宣言更新では操作後の範囲を保持する。`onViewportChanged` を共通Signalへ書き戻すと
controlledな表示とChart間の範囲同期を組み立てられる。

Navigationの既定はnullで、未指定なら入力を取り込まない。wheelは軸や凡例を除くプロット内だけで扱う。
Up・Cancel・フォーカス喪失でdragを終了する。Touchの1本指pan・2本指pinchにも同じ軸設定を使う。接点が増減した際は現在範囲から基準を取り直す。
Cancel・フォーカス喪失では全接点を解除する。Navigation指定時は親ScrollViewのTouch gestureより優先する。
Pen pan、キーによる範囲操作、
Scale単体のNavigationは提供しない。retainedの線は同じ倍率のpan時に再利用し、zoomで倍率が変われば再構築する。

## 索引付きデータページ

昇順Xの不変 `ChartSeries` に `virtualize: true` を指定すると、極値を残す折れ線LODと共通仮想スクロールのページキャッシュを使う。
予算・準備状態・元点番号・制限は[大量データのガイド](../../../docs/features/ui/charts/virtual-data.md)を参照する。
