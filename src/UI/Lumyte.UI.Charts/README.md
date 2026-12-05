# Lumyte.UI.Charts

任意の時系列描画パッケージ。UI core にチャートやデータ取得の依存を追加しない。

```csharp
using Lumyte.UI.Charts;
using static Lumyte.UI.Charts.Compose;

var start = DateTimeOffset.UnixEpoch;
var series = new TimeSeries("cpu", "CPU (%)", new TimeSeriesPoint[] {
    new(start, 20), new(start.AddSeconds(1), 40),
    new(start.AddSeconds(2), null), new(start.AddSeconds(3), 70)
}, new(0.2f, 0.6f, 1, 1));
var chart = TimeSeriesChart(
    viewport: new TimeSeriesViewport(start, start.AddMinutes(1), 0, 100),
    series: new[] { series }, width: 300, height: 160,
    automationName: "CPU usage over the last minute");
```

- `TimeSeries` は入力列をコピーする。時刻は UTC の瞬間として厳密な昇順を要求し、重複を拒否する。値は有限値か null とする。null の両側を線で結ばず、単独点は描かない。
- `TimeSeriesViewport` は時間と値の非空範囲を共有する不変値。値の幅も有限とする。定数系列にも呼び出し側で非空の表示範囲を与える。
- 系列キーはチャート内で ordinal 一意とする。系列リストも宣言への代入時にコピーする。元の配列の変更は表示へ反映しない。
- `viewport` と `series` は通常の Signal 引数に対応する。接続 thread でモデルを更新し、標準 host または `UiSurface.UpdateLayout` で適用する。独自 timer やデータ取得は持たない。
- 線を時間と値の両境界で交差計算し、body の矩形で stroke をクリップする。画面外の端点を境界へ単純に押し付けない。射影と傾きが有限 double で表せないデータは公開前に拒否する。
- 既定サイズは 320 × 160 論理単位。寸法・box modifier・Wrap・Grid は既存 UI の契約を使う。チャートは子を持たない描画末端で、focus や activation を公開しない。
- 各 mounted Element が配置時に線分を生成する。Record はコピー済み geometry のみを読み、retained scene は未変更のローカル描画を再利用する。

## 現在の範囲

これは折れ線の描画基盤であり、完成したダッシュボード製品ではない。軸ラベル・凡例は外側の Text 等で明示合成する。自動目盛り、hover、zoom、範囲選択、間引き、読み上げ用の系列値、画像 export、ネットワーク取得は含まない。

全観測を検査し、表示線分数に比例した記録を作る。大規模・高頻度データの性能保証はなく、呼び出し側が保持量を制限する。GPU と各 platform の画素検証は CPU テストとは別に必要となる。

[実行可能な CPU サンプル](../../../samples/Lumyte.UI.Charts.Sample/README.md)は既存 Wrap による折り返しと Signal の時間範囲共有を検証する。
