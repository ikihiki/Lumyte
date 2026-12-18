# UI：大量の折れ線データと仮想スクロール

大量の時系列データでは、表示範囲の外まで毎回走査・描画する必要はありません。
Xが昇順の不変系列を索引化し、表示に必要な周辺ページだけを準備します。

## 通常のChartで使う

`ChartSeries` の作成時に `virtualize: true` を指定します。

<!-- lumyte:example id=virtual-line kind=drawing2d -->
```csharp
using Lumyte.Documentation.Examples;
using Lumyte.UI.Charts;
using static Lumyte.UI.Charts.Compose;

var observations = Enumerable.Range(0, 100_000)
    .Select(i => new ChartPoint(i, Math.Sin(i / 100d)));
var series = new ChartSeries(
    "sensor", "Sensor", observations,
    new(0.15f, 0.45f, 0.85f, 1), virtualize: true);

return UiPreview.Show(() => LineChart(
    viewport: new ChartViewport(40_000, 41_000, -2, 2),
    series: new[] { series },
    navigation: new ChartNavigation(),
    width: 640, height: 240));
```

<!-- lumyte:verify -->
```csharp
int commands = example.Record().Count;
if (commands <= 0 || commands > 10_000)
{
    throw new InvalidOperationException("The visible window must produce bounded line commands.");
}
```

- 元データはコピーして保持します。入力の列挙・検証・索引構築は初回にO(N)の時間とメモリが必要です。大きな系列はUI操作中に繰り返し作り直さず、producer側で作成・保持してください。
- Xは非減少順です。同じXの点は元の順序を保ちます。降順や閉じた経路は通常の系列を使ってください。自動で並べ替えません。
- 可視X範囲の両端を二分探索し、境界をまたぐ線分のために前後の点も要求し、線幅分の画面外領域も含めます。
- 表示点数と論理幅から2の累乗の解像度を選びます。各区間の先頭・末尾・最小Y・最大Yを元の順序で残します。全点を等間隔で捨てる方式ではありません。
- nullの欠測とその隣接点も保持し、欠測をまたぐ線を作りません。欠測が多い入力は、画面幅に比例する点数まで削減できるとは限りません。
- 元データを書き換える処理ではありません。Tooltipは元系列の値・点番号を使い、マウス付近のX範囲を索引検索します。キーでの値参照は可視範囲の元データを列挙します。
- 通常の直接描画とretained sceneの両方へ同じ削減後の系列を渡します。近似後の線形状は元の全線分と同一ではありません。厳密な全線分の描画には通常の系列を使ってください。

## 仮想スクロールとの共通基盤

内部の `ChartDataViewport` は[仮想スクロールの共通基盤](../../../../src/Core/Lumyte.Virtualization/README.md)である
`VirtualViewport`、横方向の `VirtualListLayout`、`VirtualScrollRanges` を使います。
点ごとのUI要素や、別系統の無制限キャッシュは作りません。

ページは点番号空間で配置し、可視範囲に加えて前後1ページを準備、前後2ページを保持優先領域とします。
panでは同じ解像度の既存ページを再利用し、Y範囲の変更だけではデータページを作り直しません。
zoomで解像度が変わる場合はページrevisionを変更し、共通キャッシュの予算とsnapshotの寿命規則を引き継ぎます。

通常のLineChartは、系列・mounted plotごとに最大32MiB、2,048エントリーのページキャッシュを持ちます。
これは元データ・索引・描画用のコピー・GPU資産を含む総メモリ上限ではありません。
複数Chartの合計費用は利用側で管理してください。

## 多数のChartを縦方向に仮想スクロールする

UI行の仮想化と、各Chart内のデータの仮想化は別の役割です。
固定高の仮想ListBoxと組み合わせると、画面内とoverscan行だけを実体化し、各plotでも可視データページだけを準備できます。
ItemsRepeaterは全項目を実体化するため、この例では使用しません。

<!-- lumyte:example id=virtual-chart-list kind=drawing2d -->
```csharp
using System.Globalization;
using Lumyte.Documentation.Examples;
using Lumyte.UI.Collections;
using Lumyte.UI.Charts;
using static Lumyte.UI.Charts.Compose;
using static Lumyte.UI.Collections.Compose;

var series = new ChartSeries("sensor", "Sensor",
    Enumerable.Range(0, 100_000).Select(i => new ChartPoint(i, Math.Sin(i / 100d))),
    new(0.15f, 0.45f, 0.85f, 1), virtualize: true);

return UiPreview.Show(() => ListBox<int>(
    items: Enumerable.Range(0, 1000).ToArray(),
    keySelector: i => i.ToString(CultureInfo.InvariantCulture),
    itemTemplate: _ => LineChart(
        viewport: new ChartViewport(40_000, 41_000, -2, 2),
        series: new[] { series }, width: 320, height: 180),
    virtualization: new UiItemVirtualization(180, 1),
    width: 320, height: 360));
```

<!-- lumyte:verify -->
```csharp
int commands = example.Record().Count;
if (commands <= 0 || commands > 30_000)
{
    throw new InvalidOperationException("The virtual list must not draw every chart row.");
}
```

系列と索引は共有できますが、ページキャッシュはmounted plotごとに所有します。
行が仮想範囲から外れてunmountされると、そのplotのページキャッシュも解放します。
この例は不変系列を共有する配置例で、1,000種類のデータを取得・保存する機構ではありません。

## 準備時間や予算を明示して使う

時間予算で準備を分割したいアプリでは `ChartDataViewport` を直接所有します。

```csharp
using Lumyte.Virtualization;

using var data = new ChartDataViewport(series, new VirtualCacheOptions {
    MaxEntries = 512,
    MaxCpuBytes = 8 << 20,
    MaxConcurrentBuilds = 4
});
data.Update(currentViewport, pixelWidth: 640);

// owner側のフレーム処理などで、必要な間だけ繰り返す。
data.Advance(TimeSpan.FromMilliseconds(2));
using var snapshot = data.AcquireVisible();
if (snapshot.IsComplete)
{
    ChartSeries drawingSeries = data.CreateSeries();
    // 描画用のLineChartへ渡す。元の点番号はsnapshot内の各ページの値に保持される。
}
else
{
    // Pending、BudgetLimited、FailedやUnresolvedBoundsを確認し、
    // 準備中の表示・エラー・予算変更をアプリ側で扱う。
}
```

snapshotは使用後に破棄してください。参照中の旧ページも共通予算へ含まれます。
`CreateSeries()` は未準備ページを黙って省略せず、準備未完了なら例外を返します。
手動で作った描画用系列の点番号は削減後の番号です。元番号が必要ならsnapshotの対応表と元系列を使ってください。

通常のLineChartへの自動接続は、索引済みページを同期的に準備します。
フレーム時間を厳密に制御する場合や、既定キャッシュでは足りない場合は上の明示的な進行を使ってください。
`Advance` の時間予算は協調的で、単一ページの処理を強制中断するものではありません。

## 対象外

散布図の密度集約、データの非同期取得、ライブ末尾追加、可変データの差分索引更新は含みません。
ScatterChartは元の点をマーカーとして描き、折れ線用の間引きを自動適用しません。
データが更新された場合は新しい不変系列を作り、旧系列のページキャッシュはplotの更新・破棄時に解放します。
