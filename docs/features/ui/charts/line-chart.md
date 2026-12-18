# UI：チャートを組み合わせる

[注文数を表示する短い例と主な引数](../components/line-chart.md) ／ [部品一覧](../components.md)

`Lumyte.UI.Charts`は、数値のX/Y座標を入力順に直線で結ぶ、任意導入のUIパッケージです。
測定値の比較にも、平面上の経路にも使えます。日時やメトリクスに限定されません。
点を作る`ChartPoint`、系列をまとめる`ChartSeries`、表示範囲を決める`ChartViewport`を組み合わせます。

このページの例は同じC#をブラウザーと自動テストで実行します。
各見出しの操作を試すと、コードに書かれた範囲・配置の変化を確認できます。
プレビューにはWebGPU対応ブラウザーが必要です。各例は独立し、「リセット」で初期状態に戻ります。

## どちらの入口を使うか

通常は[LineChartの部品見本](../components/line-chart.md)から始めます。
点だけなら `ScatterChart`、線と点を重ねたい場合は `ChartScale(...)[...]` を使います。
このガイドでは、欠測・点の順序・複数Chartの範囲共有を順に試します。

## 最初の折れ線

まずは4点を1本の系列にします。青い線が左下から右上へ3区間で描かれます。
Xは0〜3、Yは0〜10を表示し、描画領域は320×180論理単位です。
範囲はデータの単位、幅と高さはUIの論理単位なので、両者を混同しないでください。

<!-- lumyte:example id=first-line kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Charts;
using static Lumyte.UI.Charts.Compose;

var series = new ChartSeries("growth", "Growth", new ChartPoint[]
{
    new(0, 1), new(1, 3), new(2, 6), new(3, 9),
}, SRgba<float>.Blue);
var surface = new UiSurface(LineChart(
    viewport: new ChartViewport(0, 3, 0, 10),
    series: new[] { series }, width: 320, height: 180,
    strokeWidth: 2, automationName: "Growth: X 0 to 3, Y 0 to 10"));
surface.SetViewport(new(320, 180));
surface.UpdateLayout();
return new DrawingExample2D(
    record: canvas => surface.Record(canvas),
    snapshot: () => new DrawingExampleState(Vector2.Zero, series.Color, 0),
    dispose: surface.Dispose);
```

### 確認すること

<!-- lumyte:verify -->
```csharp
if (example.Record().Count != 3)
{
    throw new InvalidOperationException("Four adjacent points must produce three line segments.");
}
```

ブラウザー用の`DrawingExample2D`は表示・入力・破棄の接続部分です。
アプリでは`LineChart(...)`を既存のUIツリーへ置きます。例の`UiSurface`も、通常はアプリのホストが管理します。
チャートはXの最小値を左、Yの最小値を下へ対応させ、X/Yを独立して線形に拡大縮小します。
この例は`axes`を省略しているため軸線・目盛りを表示しません。凡例が必要なら`legend`を指定します。

## 欠測と点の順序

`Y = null`は欠測です。前後を線でつながず、ゼロとしても描きません。
Xの間隔が広いだけでは欠測にならず、連続した有限の2点は直線で結ばれます。

次の例は右向き、上向き、左下向きの順に三角形を描きます。
Xの降順や同じXを持つ垂直線もそのまま扱い、自動ソートしません。
末尾の欠測の先にある点は孤立するため線は描かれませんが、重ねた散布図のマーカーは表示されます。
この例では`ChartScale(...)[LinePlot(...), ScatterPlot(...)]`で同じデータの線と点を合成します。

<!-- lumyte:example id=gaps-and-order kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Charts;
using static Lumyte.UI.Charts.Compose;

var series = new ChartSeries("path", "Path", new ChartPoint[]
{
    new(-2, 0), new(2, 0), new(2, 2), new(-2, 0),
    new(1, null), new(2, 2),
}, SRgba<float>.Orange);
var surface = new UiSurface(ChartScale(
    viewport: new ChartViewport(-3, 3, -1, 3), width: 320, height: 180,
    automationName: "Closed path with independent points")[
    LinePlot(series: new[] { series }, strokeWidth: 2),
    ScatterPlot(series: new[] { series }, markerSize: 6)
]);
surface.SetViewport(new(320, 180));
surface.UpdateLayout();
return new DrawingExample2D(
    record: canvas => surface.Record(canvas),
    snapshot: () => new DrawingExampleState(Vector2.Zero, series.Color, 0),
    dispose: surface.Dispose);
```

### 確認すること

<!-- lumyte:verify -->
```csharp
if (example.Record().Count != 8)
{
    throw new InvalidOperationException("The closed path has three edges and five finite point markers.");
}
```

系列は入力列をコピーした不変データです。元の配列を書き換えても表示は変わりません。
更新時は新しい`ChartSeries`を作り、系列リストを置き換えます。系列の`key`はチャート内で一意にしてください。
Xは有限値、Yは有限値かnullに限ります。範囲の両端も有限値で、最大値は最小値より大きく、差が有限である必要があります。
範囲外の線は表示境界でクリップします。端点を境界に押し付けて別の形へ変形するわけではありません。
UI描画は線幅の半分の余白で中心線をクリップしてから、パネルの矩形で線幅を切り取ります。
中心線が範囲外でも、線幅が内側へ重なる部分は通常描画・retained描画の両方で表示します。
公開の`LineChartGeometry.Build`は、線幅を含まない正規化済み中心線を返します。

## 2つのチャートで範囲を共有する

専用のダッシュボードレイアウトは不要です。既存の`Wrap`で折り返し、同じSignalを渡して表示範囲を共有できます。
青はCPU、緑はMemoryの疑似観測値で、Xは観測番号、Yはパーセントです。
最初のチャートに2系列、次のチャートにCPUだけを表示します。X=25〜30は欠測として途切れます。

- ポインターを左右へ動かすと、両方のチャートのX範囲が同時に移動します。表示幅は30です。
- クリック／タップ、またはプレビューにフォーカスしてEnterで、レイアウト幅を320と160の間で切り替えます。
- 幅320では横に2枚、幅160では縦に2枚になります。パネル自体のサイズは148×78です。

<!-- lumyte:example id=shared-dashboard kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Signals;
using Lumyte.UI;
using Lumyte.UI.Charts;
using static Lumyte.UI.Charts.Compose;
using static Lumyte.UI.Compose;

var bounds = Signal.Create(new ChartViewport(0, 30, 0, 100));
ChartPoint[] points = Enumerable.Range(0, 61).Select(i =>
    new ChartPoint(i, i is >= 25 and <= 30 ? null : 50 + (30 * Math.Sin(i / 5d)))).ToArray();
var cpu = new ChartSeries("cpu", "CPU (%)", points, new(0.2f, 0.6f, 1, 1));
var memory = new ChartSeries("memory", "Memory (%)", points.Select(p => p with { Y = p.Y / 2 }), new(0.2f, 0.8f, 0.4f, 1));
var surface = new UiSurface(Wrap(spacing: 12, runSpacing: 12)[
    LineChart(viewport: bounds, series: new[] { cpu, memory }, width: 148, height: 78, automationName: "CPU and memory"),
    LineChart(viewport: bounds, series: new[] { cpu }, width: 148, height: 78, automationName: "CPU")]);
float layoutWidth = 320;
int revision = 0;
surface.SetViewport(new(layoutWidth, 180));
surface.UpdateLayout();
return new DrawingExample2D(
    record: canvas =>
    {
        surface.UpdateLayout();
        surface.Record(canvas);
    },
    snapshot: () => new DrawingExampleState(new((float)bounds.Value.MinimumX, surface.RootElement.Children[1].Bounds.Y), cpu.Color, revision),
    pointerMove: position =>
    {
        double minimum = Math.Clamp(position.X / 320d, 0, 1) * 30;
        bounds.Value = new(minimum, minimum + 30, 0, 100);
        surface.UpdateLayout();
        revision++;
    },
    click: () =>
    {
        layoutWidth = layoutWidth == 320 ? 160 : 320;
        surface.SetViewport(new(layoutWidth, 180));
        surface.UpdateLayout();
        revision++;
    },
    dispose: surface.Dispose);
```

### 確認すること

新しい状態で初期描画、範囲移動、折り返し、元の幅への復帰を検証します。

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0 || example.Snapshot.Position != new Vector2(0, 0))
{
    throw new InvalidOperationException("The dashboard must start with two populated plots.");
}

example.MovePointer(new Vector2(320, 0));
if (example.Snapshot.Position.X != 30 || example.Record().Count == 0)
{
    throw new InvalidOperationException("The shared range must move to X=30..60.");
}

example.Click();
if (example.Snapshot.Position.Y <= 0)
{
    throw new InvalidOperationException("The dashboard must use its narrow layout.");
}

example.Click();
if (example.Snapshot.Position.Y != 0 || example.Snapshot.Revision != 3)
{
    throw new InvalidOperationException("The dashboard must restore its wide layout.");
}
```

この例の範囲変更は明示的なSignal更新であり、チャート組み込みのpan／zoom操作ではありません。
同様に、日時を使う場合は利用側で共通原点からの経過秒などへ変換し、日時書式とタイムゾーンも利用側で扱います。
取得・ライブ更新・更新停止の仕組みはチャートには含みません。

## 表示範囲をzoom／panする

[Navigationの設定と状態管理](navigation.md)では、操作の種類・軸指定・Signal同期とリセットを説明しています。

通常の `LineChart`／`ScatterChart` に `navigation: new ChartNavigation()` を指定すると、
プロット内のマウスドラッグでpan、ホイールでポインター位置を中心にzoomできます。
`panAxes` と `zoomAxes` はそれぞれ `X`・`Y`・`Both`・`None` を選べます。既定は両軸です。
既定のChartは操作を取り込まず、既存の読み取り用表示を維持します。

通常のアプリではホストのpointer／wheelをそのまま使います。**このカードは入力の再生例です。**
クリック（またはEnter）ごとに、Xだけのzoom → 右へのdrag → zoom-out → 初期範囲へ戻す、
という固定の通常入力を配送します。カードのホイールや押下・解放の全経路を追加する例ではありません。

<!-- lumyte:example id=viewport-navigation kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Signals;
using Lumyte.UI;
using Lumyte.UI.Charts;
using static Lumyte.UI.Charts.Compose;

var initial = new ChartViewport(0, 30, 0, 100);
var bounds = Signal.Create(initial);
var options = new ChartNavigation(panAxes: ChartNavigationAxes.X, zoomAxes: ChartNavigationAxes.X);
var values = new ChartSeries("data", "Observations", Enumerable.Range(0, 61)
    .Select(i => new ChartPoint(i, 50 + (30 * Math.Sin(i / 5d)))), new(0.15f, 0.45f, 0.85f, 1));
var surface = new UiSurface(LineChart(viewport: bounds, series: new[] { values },
    navigation: options, onViewportChanged: viewport => bounds.Value = viewport));
surface.SetViewport(new(320, 180));
surface.UpdateLayout();
int step = 0;
return new DrawingExample2D(
    record: canvas => { surface.UpdateLayout(); surface.Record(canvas); },
    snapshot: () => new DrawingExampleState(new((float)bounds.Value.MinimumX,
        (float)(bounds.Value.MaximumX - bounds.Value.MinimumX)), values.Color, step),
    click: () =>
    {
        var center = new Vector2(160, 90);
        if (step == 0 || step == 2)
        {
            surface.Dispatch(new UiWheelInput(center, new(0, step == 0 ? -120 : 120)));
        }
        else if (step == 1)
        {
            surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, center));
            surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, center + new Vector2(48, 0)));
            surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, center + new Vector2(48, 0)));
        }
        else
        {
            bounds.Value = initial;
        }

        step = (step + 1) % 4;
        surface.UpdateLayout();
    },
    caption: () => $"X={bounds.Value.MinimumX:F1}..{bounds.Value.MaximumX:F1}; next step {step + 1}/4",
    dispose: surface.Dispose);
```

<!-- lumyte:verify -->
```csharp
example.Click();
float zoomed = example.Snapshot.Position.X;
if (example.Snapshot.Position.Y >= 30 || zoomed <= 0)
{
    throw new InvalidOperationException("Wheel input must zoom the X range.");
}

example.Click();
if (example.Snapshot.Position.X >= zoomed)
{
    throw new InvalidOperationException("Dragging right must pan the X range left.");
}

example.Click();
example.Click();
if (example.Snapshot.Position != new Vector2(0, 30) || example.Record().Count == 0)
{
    throw new InvalidOperationException("Explicit application range must restore the initial view.");
}
```

Chartが現在範囲を管理し、`onViewportChanged` は操作で範囲が変わった後に通知します。
通知を共通Signalへ書けば他Chartも追従します。元の宣言を書き換える機能ではありません。
外部から異なる `viewport` を渡すと、その明示範囲を優先します。
同じ宣言で別の部品だけを更新しても、操作後の範囲は保持します。
マウスドラッグは4論理単位の閾値を越えてから範囲を動かし、Up／Cancel／フォーカス喪失で終了します。
Touchでは1本指のpanと2本指のpinchに対応します。2本指の距離比でzoomし、中心の移動でpanします。
片方の指を離した後も、残った指で飛びなくpanを続けられます。Cancelでは2本とも解除します。
Navigationを指定したChartは親ScrollViewよりTouch操作を優先します。Penのpan、キーによるzoom／pan、範囲選択は含みません。

## 通常のChartと高度な合成

通常は`LineChart`または`ScatterChart`を使います。データと表示範囲を渡すと、
mountedコンポーネントが範囲を保持し、内部で`ChartScale`と対応するPlotを組み立てます。
プロット引数はありません。`viewport`と`series`のSignal更新もこの入口で受け付けます。

線と点を重ねる場合だけ、既存Composeの子指定記法`[]`を使って組み立てます。
`children:`や`plots:`引数ではありません。

```csharp
var mixed = ChartScale(viewport: range, width: 320, height: 180)[
    LinePlot(series: new[] { series }, strokeWidth: 2),
    ScatterPlot(series: new[] { series }, markerSize: 6)
];
```

全ての子は同じX/Y範囲・同じ内側領域へ配置され、後に指定した子が手前になります。
Plot単独では使用できません。直接の親として`ChartScale`が必要です。
高度な合成では利用側が共通の`range`を管理します。
通常のChart同士では内部状態を共有しません。明示的に同じSignalを渡すと同期できます。

`ScatterPlot`は孤立した有限点も描き、欠測点は描きません。点同士を結びません。
`markerSize`は直径で、UIの論理単位です。範囲を変更しても直径は変わりません。
中心が範囲外でもマーカーが内側へ重なる場合は描画し、親の領域でクリップします。

### 外側の軸・目盛り

`axes: new ChartAxes(labelProvider)`をChartまたはScaleへ指定すると、左と下の余白へ
軸線・線形目盛り・数値ラベルを表示します。`labelProvider`は既存の
`Lumyte.UI.Media.ITextLayoutProvider`で、フォントの所有権は利用側に残ります。
`formatX`・`formatY`で単位や日時へ変換でき、既定はInvariantCultureの数値書式です。
`intervals`は両軸共通の目標間隔数で1〜20、既定4です。
既定では1・2・5×10の累乗の読みやすい間隔を選び、表示範囲内の目盛りだけを配置します。
表示範囲自体は拡張しません。極端な範囲で刻みを表現できない場合は両端を使います。
従来の等分目盛りは`automaticTicks: false`で指定できます。

軸を付けた場合も、全Plotへは余白を除いた同一の描画領域を渡します。
左右・上下の余白は、実際のラベルの幅と高さから求めます。
同じ軸上で隣り合うラベルの間隔が4論理単位未満になる場合は、一部のラベルを非表示にします。
目盛り線は残します。ラベルの改行・回転や最適配置の探索は行いません。
パネルがラベル領域より小さい場合は描画領域がゼロになることがあります。
既存のplot-only表示を維持するため`axes`の既定値はnullです。

### 系列を説明する凡例

通常のChartでは`legend: new ChartLegendOptions(labelProvider)`で凡例を有効にします。
線グラフは線、散布図は点の記号と系列名を表示します。横幅に収まらない項目は次の行へ折り返します。
Chartは凡例の高さを先に確保し、残りへScaleを配置します。

```csharp
var chart = LineChart(
    viewport: range,
    series: new[] { series },
    axes: new ChartAxes(labelProvider),
    legend: new ChartLegendOptions(labelProvider));
```

高度な合成では、`ChartLegend`をScaleの外側へ既存のStackやFlexで配置できます。
`labels`へinterface型の変数を渡すときは、既存Composeの引数規則に従い
`UiArgument<ITextLayoutProvider?>.Constant(labelProvider)`で包みます。
`showLines`・`showMarkers`で記号を選べます。既定は両方を表示します。
凡例は系列の表示・非表示を切り替える操作は持ちません。

### 観測点の値を確認する

通常の`LineChart`と`ScatterChart`は、`inspection`を指定するとhover・クロスヘア・値表示を有効にできます。
指定しない場合は従来の読み取り専用表示のままで、フォーカスも受け取りません。

```csharp
var chart = LineChart(
    viewport: range,
    series: new[] { series },
    inspection: new ChartInspection(labelProvider,
        hitRadius: 12,
        format: point => $"{point.SeriesName}: X={point.X:G6}, Y={point.Y:G6}"));
```

- ポインターから12論理単位以内の、表示範囲内の観測点を選びます。距離は設定できます。
- 折れ線上の補間値ではなく、入力した点そのものを表示します。欠測点は選びません。
- 同じ距離で重なる場合は後の系列・後の点を優先します。
- 軸・凡例上、描画領域からの離脱、フォーカス喪失では選択表示を解除します。
- クリック／タップでフォーカスを与えられます。Tabでもチャートへ移れます。
- フォーカス中の右／下矢印は次の点、左／上矢印は前の点、Home／Endは先頭／末尾、Escapeは解除です。
- キーボードでは系列の指定順・点の入力順に移動し、欠測と範囲外の点を飛ばします。

選択状態は具体的なChartのmounted Elementが管理し、`Selection`から不変の
`ChartSelection`を取得できます。データのX/Y値・系列キー・入力時の点番号を含みます。
値表示はプロット領域内へ配置し、領域を超える部分をクリップします。

hoverはポインターをcaptureせず、通常のMoveを消費しません。
値表示は別の描画レイヤーを更新し、既存の線分チャンクは再生成しません。
通常の系列の探索は全点走査です。索引化した系列では可視X範囲を絞り、hoverはポインター付近のX範囲を検索します。
2D空間インデックス・大量点での応答時間保証・カーソル同期は未対応です。
この操作機能は通常のChart向けで、`ChartScale`単独の合成にはまだ公開していません。
zoom／panは別途 `navigation` を指定します。範囲選択の操作は含みません。

## 仮想化と現在の制限

retained scene経路では、入力順に最大256線分ずつのチャンクをScene所有Viewportへ登録します。
Boundsはstrokeを含み、画面外のチャンクを描画準備から除外します。
通常のチャンクでは、X/Yの倍率が同じまま表示範囲を移動した場合は、カメラだけを変更してノードと描画命令を再利用します。
倍率、サイズ、系列、線幅が変わる場合は全チャンクを再構築します。
極端な座標でチャンクを安全かつ十分な精度でfloatへ変換できない場合は、表示範囲内にクリップした記録へ切り替えます。
この場合はpan時にも再クリップします。大きな有限値の交点は必要に応じて厳密な整数比で計算します。

このページのブラウザープレビューは通常の`UiSurface.Record`をWebGPUで描画します。
retained sceneの画面外除外やGPU転送量のデモではありません。
未変更sceneの再利用とpan時のチャンク同一性は[チャートのテスト](../../../../tests/UI/Lumyte.UI.Charts.Tests/Cpu/LineChartTests.cs)で別途検証します。
通常の系列では全点走査、末尾だけの差分更新、間引きは最適化していません。全期間を表示すれば全チャンクが可視になります。
大量の昇順X系列には[仮想データページと間引き](virtual-data.md)を明示的に有効にできます。
大量の点を渡せば常に軽くなる、という保証ではありません。

自動目盛り・凡例・点マーカーと、通常ChartでのTooltip・キーによる値参照は利用できます。
通常Chartのzoom／panは `navigation` で有効にできます。範囲選択・対数軸は未対応です。
`automationName`はチャートの説明用で、系列値の読み上げや操作を提供するものではありません。
数値の一覧が必要なら、外側にTextやDataGridを併置してください。

詳しいAPI契約は[パッケージREADME](../../../../src/UI/Lumyte.UI.Charts/README.md)、
実行例の仕組みとビルド手順は[ドキュメント基盤](../../../../tools/docs/README.md)を参照してください。

## 参考にした説明構成

- [ScottPlot: Scatter Plot](https://www.scottplot.net/cookbook/5/Scatter/)：最小のX/Y例から、線の表現やデータの扱いを独立した例へ進める構成。
- [Chart.js: Line Chart](https://www.chartjs.org/docs/latest/charts/line.html)：系列のデータ、見た目、欠測の扱いを分けて説明する構成。

説明構成の参考であり、これらのライブラリへの依存・互換API・機能の同等性を意味しません。

[チャートAPIリファレンス](reference.md) — 散布図、Scale／Plot、軸・凡例・Inspectionの既定値と制約。
