# ADR-UI-0041: 明示した表示範囲で時系列の折れ線を描く

- 状態: 採用
- 日付: 2026-12-06
- 基準コミット: `36d4b29a794903403a38e9d43e972f06c94373da`

## 背景

メトリクス画面の利用者は時間と値の範囲を揃え、欠測を区別して系列を比較する必要がある。基準コードの `src/UI/Lumyte.UI/UiElement.cs` と `src/Graphics/Lumyte.Graphics.Drawing2D/Model/DrawingCanvas2D.cs` には独自部品と線の描画経路があるが、時系列の検証と交差計算はアプリごとの実装になる。

## 決定

任意の `Lumyte.UI.Charts` に読み取り専用の折れ線を追加する。入力をコピーする不変系列と明示した表示範囲を受け取り、既存 Element の配置と描画へ接続する。データ取得、時計、フォントとレイアウトの専用管理を持たず、他の UI と同じ合成を使う。

### 利用者の変更前・変更後

変更前はアプリが独自 Element を定義し、欠測の判定と `DrawingCanvas2D.DrawLine` の座標を計算する。変更後は次の追加 API で同じ描画を指定する。

```csharp
using Lumyte.UI.Charts;
using static Lumyte.UI.Charts.Compose;

var start = DateTimeOffset.UnixEpoch;
var samples = new TimeSeriesPoint[] {
    new(start, 20), new(start.AddSeconds(1), 40),
    new(start.AddSeconds(2), null), new(start.AddSeconds(3), 30)
};
var cpu = new TimeSeries("cpu", "CPU (%)", samples, new(0, 0.5f, 1, 1));
var chart = TimeSeriesChart(
    viewport: new TimeSeriesViewport(start, start.AddSeconds(10), 0, 100),
    series: new[] { cpu }, width: 300, height: 160);
```

最初の二点だけが線で結ばれ、欠測から最後の一点への線は作られない。通常の `UiSurface` や Application が宣言を所有し、終了時に解放する。図の外側のラベルや操作部品は既存 UI で合成する。

### コピーと表示範囲

系列は UTC の瞬間で厳密な昇順を要求する。有限でない値と重複時刻は `TimeSeries` の生成時に拒否する。`TimeSeriesViewport` の生成時に逆転・空範囲と有限でない値の幅を拒否する。

```csharp
samples[0] = new(start, 90); // cpu のコピー済み観測値 20 は変わらない。
var invalid = new TimeSeriesViewport(start, start, 0, 100); // ArgumentOutOfRangeException。
```

チャートの採用時には系列キーの重複と数値射影を検査する。射影または傾きが有限 double で表せなければ失敗する。通常の tree 準備が失敗した場合は既存の公開 tree を保持し、描画中に検証や利用者 callback を実行しない。

### 共有と資源の寿命

複数チャートへ同じ範囲の Signal を渡す。モデルの更新は呼び出し側が接続 thread へ配送し、ホストの通常更新で適用する。

```csharp
var range = Lumyte.Signals.Signal.Create(
    new TimeSeriesViewport(start, start.AddSeconds(10), 0, 100));
var first = TimeSeriesChart(viewport: range, series: new[] { cpu });
var second = TimeSeriesChart(viewport: range, series: new[] { cpu });
range.Value = new(start, start.AddSeconds(20), 0, 100);
```

通常の Signal 購読の寿命を使い、系列ごとの独立 timer は追加しない。geometry は Element が持つ CPU の値であり、GPU 資源を所有しない。既存の描画記録と GPU 提示の寿命は変更しない。

### API 差分

次の型を `Lumyte.UI.Charts` に追加する。既存 API の削除や保証の変更はない。

```diff
+namespace Lumyte.UI.Charts;
+
+public readonly record struct TimeSeriesPoint(DateTimeOffset Time, double? Value);
+public sealed class TimeSeries
+{
+    // 入力をコピーし、有限値・昇順時刻・単位 sRGB 色を検証する。
+    public TimeSeries(string key, string name, IEnumerable<TimeSeriesPoint> points, SRgba<float> color);
+    public string Key { get; }
+    public string Name { get; }
+    public IReadOnlyList<TimeSeriesPoint> Points { get; }
+    public SRgba<float> Color { get; }
+}
+public sealed record TimeSeriesViewport
+{
+    // 時間と値に正の幅を要求する。値と幅は有限とする。
+    public TimeSeriesViewport(DateTimeOffset start, DateTimeOffset end, double minimum, double maximum);
+}
+public readonly record struct ChartSegment(Vector2 Start, Vector2 End);
+public static class TimeSeriesGeometry
+{
+    // 欠測を跨がず、単位矩形との交点を返す。
+    public static IReadOnlyList<ChartSegment> Build(TimeSeries series, TimeSeriesViewport viewport);
+}
+// Compose.Definitions 内の Composable 宣言。通常の factory と Signal adapter を生成する。
+public partial class TimeSeriesChart : Lumyte.UI.Compose.Definitions.Widget
+{
+    public TimeSeriesViewport Viewport { get; set; }
+    public IReadOnlyList<TimeSeries> Series { get; set; }
+    public float StrokeWidth { get; set; } // 既定 1。有限かつ正。
+}
```

## 検討した代替案

- 各アプリの独自 Element に計算を残す案は依存を増やさないが、欠測と clipping の意味が分かれるため共通化する。
- UI core に chart を加える案は参照が簡単になるが、基本 UI に時系列の概念を持ち込むため任意パッケージとする。
- 点ごとに Widget を作る案は通常の hit test を再利用できるが、観測数に比例した UI の実体を必要とするため線の記録を使う。

## 結果と影響

既存 Wrap や Grid でチャートを配置でき、表示範囲を Signal で共有できる。値軸は明示指定であり、自動目盛り、操作、間引き、ネットワーク取得と系列値の読み上げは提供しない。全観測の検査と線分の記録が必要なため、呼び出し側が保持量を制限する。

検証ではコピー、時刻の offset、欠測、境界との交点、無効な再構築後の旧 tree、Signal 更新後の Element 保持と retained 描画の再利用を確認する。CPU の検証を GPU 画素、NativeAOT や全プラットフォームの動作保証として扱わない。
