# ADR-UI-0041: 単位に依存しない X/Y の折れ線を描く

- 状態: 採用
- 日付: 2026-12-06
- 更新日: 2026-12-10（座標と表示範囲を汎用 X/Y に統一）
- 基準コミット: `36d4b29a794903403a38e9d43e972f06c94373da`

## 背景

チャートの利用者は数値、距離、日時などの単位を選び、二軸の値を比較する必要がある。基準コードの `src/UI/Lumyte.UI/UiElement.cs` と `src/Graphics/Lumyte.Graphics.Drawing2D/Model/DrawingCanvas2D.cs` には独自部品と線の描画経路があるが、系列の検証と交差計算はアプリごとの実装になる。

## 決定

任意の `Lumyte.UI.Charts` に汎用 X/Y の読み取り専用折れ線を追加する。入力をコピーする不変系列と独立した二軸の表示範囲を受け取り、既存 Element の配置と描画へ接続する。日時、時計、単位の解釈や専用レイアウトは持たず、他の UI と同じ合成を使う。

### 利用者の変更前・変更後

変更前はアプリが独自 Element を定義し、欠測の判定と `DrawingCanvas2D.DrawLine` の座標を計算する。変更後は次の追加 API で同じ描画を指定する。

```csharp
using Lumyte.UI.Charts;
using static Lumyte.UI.Charts.Compose;

var points = new ChartPoint[] {
    new(-2.5, 20), new(0, 40), new(1, null), new(3, 30)
};
var curve = new ChartSeries("curve", "Curve", points, new(0, 0.5f, 1, 1));
var chart = LineChart(
    viewport: new ChartViewport(-5, 5, 0, 100),
    series: new[] { curve }, width: 300, height: 160);
```

最初の二点だけが線で結ばれ、欠測から最後の一点への線は作られない。通常の `UiSurface` や Application が宣言を所有し、終了時に解放する。図の外側のラベルや操作部品は既存 UI で合成する。

### 順序と欠測

系列は有限な X と、有限値または null の Y を要求する。点をコピーして入力順に結び、X の単調性や一意性は要求しない。時系列を昇順に整理する必要がある場合は利用側で行う。

```csharp
var path = new ChartSeries("path", "Path", new ChartPoint[] {
    new(1, 0), new(0, 0), new(0, 1), new(1, 0)
}, new(0, 0.5f, 1, 1));
```

この例は降順の辺、垂直の辺と閉じる辺をそのまま持つ。重複する X を削除せず、null の Y をゼロへ置換しない。

### 二軸の範囲と数値検査

`ChartViewport` の生成時に、それぞれの軸について逆転・空範囲と有限でない値の幅を拒否する。二軸を独立して線形に正規化し、描画座標でだけ Y を反転する。

```csharp
var bounds = new ChartViewport(-2.5, 7.5, -1000, 3000);
var invalid = new ChartViewport(0, 0, 0, 100); // ArgumentOutOfRangeException。
```

有効な例では X=-2.5 が左端、Y=-1000 が下端になる。チャートの採用時には系列キーの重複と数値射影を検査する。射影または傾きが有限 double で表せなければ失敗し、通常の tree 準備が失敗した場合は既存の公開 tree を保持する。

### 単位と Signal の共有

座標の単位とラベルは利用側で管理する。例えば日時を共通の原点からの秒数へ変換すれば、チャートへ時刻型を持ち込まずに時系列を表現できる。

```csharp
var origin = DateTimeOffset.UnixEpoch;
var timestamp = origin.AddSeconds(30);
var point = new ChartPoint((timestamp - origin).TotalSeconds, 42);
```

この例の X は 30 になる。チャートはタイムゾーン、日時の表示形式や数値単位を解釈しない。

複数チャートへ同じ範囲の Signal を渡す。モデルの更新は呼び出し側が接続 thread へ配送し、ホストの通常更新で適用する。

```csharp
var range = Lumyte.Signals.Signal.Create(new ChartViewport(-5, 5, 0, 100));
var first = LineChart(viewport: range, series: new[] { curve });
var second = LineChart(viewport: range, series: new[] { curve });
range.Value = new(-10, 10, 0, 100); // Y 範囲を保ち、X 範囲だけを変更する。
```

通常の Signal 購読の寿命を使い、系列ごとの独立 timer は追加しない。geometry は Element が持つ CPU の値であり、GPU 資源を所有しない。既存の描画記録と GPU 提示の寿命は変更しない。

### API 差分

次の型を `Lumyte.UI.Charts` に追加する。既存 API の削除や保証の変更はない。

```diff
+namespace Lumyte.UI.Charts;
+
+public readonly record struct ChartPoint(double X, double? Y);
+public sealed class ChartSeries
+{
+    // 入力をコピーし、有限座標と単位 sRGB 色を検証する。入力順を保つ。
+    public ChartSeries(string key, string name, IEnumerable<ChartPoint> points, SRgba<float> color);
+    public string Key { get; }
+    public string Name { get; }
+    public IReadOnlyList<ChartPoint> Points { get; }
+    public SRgba<float> Color { get; }
+}
+public sealed record ChartViewport
+{
+    // 両軸の値と幅を有限とし、それぞれに正の幅を要求する。
+    public ChartViewport(double minimumX, double maximumX, double minimumY, double maximumY);
+    public double MinimumX { get; }
+    public double MaximumX { get; }
+    public double MinimumY { get; }
+    public double MaximumY { get; }
+}
+public readonly record struct ChartSegment(Vector2 Start, Vector2 End);
+public static class LineChartGeometry
+{
+    // 欠測を跨がず、単位矩形との交点を返す。
+    public static IReadOnlyList<ChartSegment> Build(ChartSeries series, ChartViewport viewport);
+}
+public static partial class Compose
+{
+    public static partial class Definitions
+    {
+        // Composable 宣言。通常の factory と Signal adapter を生成する。
+        public partial class LineChart : Lumyte.UI.Compose.Definitions.Widget
+        {
+            public ChartViewport Viewport { get; set; }
+            public IReadOnlyList<ChartSeries> Series { get; set; }
+            public float StrokeWidth { get; set; } // 既定 1。有限かつ正。
+        }
+    }
+}
```

## 検討した代替案

- 時系列専用の型を chart の中核にする案は日時の利用が簡単になるが、距離や任意の数値を X に使うたびに別 API が必要になるため、単位の変換を利用側へ分離する。
- 各アプリの独自 Element に計算を残す案は依存を増やさないが、欠測と clipping の意味が分かれるため共通化する。
- UI core に chart を加える案は参照が簡単になるが、基本 UI に系列の概念を持ち込むため任意パッケージとする。
- 点ごとに Widget を作る案は通常の hit test を再利用できるが、観測数に比例した UI の実体を必要とするため線の記録を使う。

## 結果と影響

既存 Wrap や Grid でチャートを配置でき、X/Y の表示範囲を Signal で共有できる。軸は明示指定の線形スケールであり、自動目盛り、操作、対数軸、間引き、ネットワーク取得と系列値の読み上げは提供しない。全観測の検査と線分の記録が必要なため、呼び出し側が保持量を制限する。

検証ではコピー、任意の点順序、欠測、負数・小数、二軸の独立変換、境界との交点、無効な再構築後の旧 tree、Signal 更新後の Element 保持と retained 描画の再利用を確認する。CPU の検証を GPU 画素、NativeAOT や全プラットフォームの動作保証として扱わない。
