# ADR-GRAPHICS-0075: 動的形状の入力と内部描画方式を分離する

- 状態: 提案
- 日付: 2026-12-06
- 基準コミット: `98db8c03e837d6c0a753607c09ee26b32d3f4d6b`
- 変更関係: 一部変更
- 変更元: [GRAPHICS-0019の決定](GRAPHICS-0019-2d-paths-and-strokes.md#決定)、[GRAPHICS-0020の決定](GRAPHICS-0020-2d-images-and-meshes.md#決定)
- 変更対象: 動的パスの内部表現、再利用の単位、公開メッシュ入力の用途
- 継続する判断: パスとpaintの記録、描画順、fill rule、capとjoin、画像とGPU資源の所有契約

## 背景

地図などの利用者は輪郭や中心線を持ち、表示位置やスタイルを変更する。基準実装はパスを受け取れるが、strokeの準備で三角形へ展開し、fragmentでその内外を評価する。表示位置の更新を形状全体の再生成に結び付けず、描画方式の選択と資源の再利用を二次元描画側へ集約する必要がある。

比較元は基準コミットの`src/Graphics/Lumyte.Graphics.Drawing2D/Rendering/DrawingProgram2D.cs`の`Stroke`、`Rendering/PathFlattening2D.cs`の`Stroke`、`Model/DrawingCanvas2D.cs`の`StrokePath`と`DrawMesh`である。これらのパスは公開APIの入力と、描画のための内部三角形を区別する。

## 決定

動的な内容は形状、線のスタイル、paint、配置を渡し、Drawing2Dが内部表現と描画方式を選ぶ。公開メッシュ入力はオフラインでコンパイルした形状の表示用とし、内部の三角形生成は許可する。具体的な既定アルゴリズムと公開メッシュ入力の強制方法は未決定のため、本文全体は提案とする。

### 利用者の変更前・変更後

基準時点でも地図は`StrokePath`と`FillPath`を使用できる。動的形状の描画記録に三角形配列を要求せず、利用者の記述を維持したまま内部処理を変更する。

以下は既存APIによる道路の記録であり、`road`、`paint`、`style`は初期化済みとする。描画先の用意、提出とGPU完了待ちは省略する。

```csharp
var canvas = new Canvas2D();
canvas.Begin();
canvas.StrokePath(road, paint, style);
DrawList2D content = canvas.End();
```

変更後も同じコードを使う。三角形を生成するか、線分や曲線から直接coverageを評価するかは、呼び出し側の契約に含めない。

配置だけを変更する場合は、不変な内容と配置を分ける。以下も既存APIを用い、`content`は上の記録、`cameraTransform`は表示する配置とする。

```csharp
using var scene = new DrawingScene2D();
DrawingNodeId2D node = scene.Insert(scene.Root, 0, content);
scene.SetTransform(node, cameraTransform);
// 次の表示位置でもcontentを再記録せず、同じnodeへSetTransformする。
```

基準実装の`DrawingScene2D`は内容と配置の変更を分けて記録する。変更後は、その分離を内部の形状とGPU資源の再利用にも適用する。これは未変更のフレームを描画しないという契約ではなく、毎回描画する場合にも不要な準備を繰り返さない契約である。

### 入力と内部処理の責務

| 層 | 所有する判断 |
| --- | --- |
| 地図などの利用側 | データ取得、形状とスタイルの意味、可視内容の追加と削除、配置 |
| Drawing2Dの公開入力 | 不変パス、stroke、fill rule、paint、clip、描画順 |
| Drawing2Dの内部処理 | 曲線の近似、形状の展開、索引、可視判定、方式選択、GPU転送と資源保持 |
| GPUバックエンド | デバイス機能に対応するパイプライン、バッファ、同期と提出 |

地図専用のタイルIDをDrawing2Dへ要求しない。利用側は同じ不変パスや描画内容のidentityを保ち、内容が変わるときだけ置き換える。内部方式に応じて実行時の三角形、パッチ、辺、境界のcoverageを生成できるが、それらを利用側へ管理させない。

オフラインでコンパイルしたメッシュは`DrawMesh`の用途とする。現在の`Mesh2D`コンストラクターは三角形の由来を検証できないため、この用途制限が既に型で保証されるとは扱わない。生成済みアセットを表す公開型やローダーの要否は、別途決定する事項とする。

### 再利用と無効化

内部では不変の入力形状、形状から作った派生データ、GPU常駐データ、今回の配置と実行資源を区別する。すべてを一つの画面座標依存バッチとして保持しない。

| 変更 | 保持するもの | 更新対象 |
| --- | --- | --- |
| 静止したまま再描画 | 入力、派生形状、GPU常駐データ | 今回の実行と同期 |
| 平行移動 | 入力、移動に依存しない派生形状とGPUデータ | 変換、可視判定、画面上の分割やcoverage |
| 色や透明度 | 入力、同じ線幅の派生形状 | paintと関連するGPUデータ |
| 線幅、cap、join | 入力パス | 方式が依存する派生形状、bounds、GPUデータ |
| パスの変更 | 他の未変更形状 | 変更した形状とその派生データ |
| ズーム、DPI、非等方変換 | 入力、精度条件を満たす派生データ | 画面上の誤差や線幅に依存する部分 |
| GPUデバイスの変更 | CPU入力と有効なCPU派生データ | そのデバイスのGPU資源 |

再利用キーには、入力のidentity、形状に関わるstyle、近似精度、方式とデバイス世代など、実際に結果を変える条件を含める。平行移動を局所座標の形状キーへ混ぜず、画面上のcoverageを局所座標の形状として再利用しない。画面上の線幅を一定にする用途では、変換と線幅の補正を合わせて評価する。

保持データはデバイスごとの所有者が持ち、実行ごとに借用する。[GRAPHICS-0074の決定](GRAPHICS-0074-contract-based-graphics-pipelines.md#決定)に従い、パイプライン定義へ実行中の資源を保存しない。GPU使用中の資源を上書きせず、予算による破棄とデバイス喪失も世代と使用完了を確認して処理する。

### 命令列の参照配置（追加提案）

不変な命令列を配置する場合は、子の命令をコピーせずに参照するAPIを追加する。これは同じ内容を複数箇所に配置し、位置だけを更新するための提案である。公開APIと内部の配送方法は未実装であり、既存の`Replay`は維持する。

比較元は基準コミットの`Model/DrawingCanvas2D.cs`の`Replay`である。既存のコードは子の全命令を親へ追加する。

```csharp
canvas.Save();
try
{
    canvas.ConcatTransform(placement);
    canvas.Replay(content);
}
finally
{
    canvas.Restore();
}
```

変更後は、初期化済みの同じ`content`と`placement`を次のように渡す。GPU提出と資源解放は既存hostの契約に従う。

```csharp
canvas.DrawContent(content, placement);
```

単一配置は現在のtransform・clipを捕捉した参照命令を1件追加する。子の記録済み変換、明示した配置、親canvasの変換を順に合成する。親clipを子の変換で動かさず、呼出し後のcanvas状態も変更しない。配置を省略した場合はidentityとする。

複数配置は渡された順に実行し、配列を記録時にコピーする。呼出し元のSpanは保持しない。不正な内容や行列を追加前に検証し、一件でも失敗した場合は全体を追加しない。

```csharp
// instancesは内容と配置を設定済み。呼出し後は元配列を再利用できる。
canvas.DrawContentInstances(instances);
```

参照は合成用の画像やgroup opacityを作らない。描画順と各命令の合成規則を保ち、内容の解析・device形状・frameの配置を別に保持する。全件の命令コピーへ戻すことを最適化経路とは扱わない。既存sceneのノード間batch統合規則は変更しない。

幅を配置先の座標で指定するstrokeも提案する。`Local`は既存の動作を維持し、`ContentParent`は中心線を直近の参照配置の親へ写してから幅・cap・joinを評価する。親canvasの変換とDPIはその後に作用する。

```csharp
// builderは中心線を追加済み。paintとcontentCanvasは初期化済み。
contentCanvas.StrokePath(builder.Build(), paint, new StrokeStyle2D
{
    Width = 3,
    MetricSpace = StrokeMetricSpace2D.ContentParent,
});
```

この線を`DrawContent(content, placement)`で配置すると、placementによる拡大縮小は中心線へ作用する。幅は配置先の3単位とし、親UIの変形は中心線と幅の両方に作用する。MiterLimitは無次元値を保つ。最上位の直接準備では、そのDrawListの外側の配置をidentityとみなす。

追加する公開APIの差分は以下とする。未知のenum値、非有限行列、null内容は記録を変更せず拒否する。

```diff
 namespace Lumyte.Graphics.Drawing2D
 {
+    public enum StrokeMetricSpace2D { Local = 0, ContentParent = 1 }
+
+    // Contentは非null、Transformは有限であることを記録時に検証する。
+    public readonly record struct DrawingContentInstance2D(
+        DrawList2D Content, Matrix3x2 Transform);
+
     public sealed record StrokeStyle2D
     {
+        // 既定のLocalは既存の線幅の意味を維持する。
+        public StrokeMetricSpace2D MetricSpace { get; init; } = StrokeMetricSpace2D.Local;
     }

     public abstract class DrawingCanvas2D
     {
+        // 非recording時はInvalidOperationException、nullはArgumentNullException。
+        public void DrawContent(DrawList2D content);
+        // 非有限transformはArgumentOutOfRangeException。子命令はコピーしない。
+        public void DrawContent(DrawList2D content, Matrix3x2 transform);
+        // 順序付き配置をsnapshotする。空Spanは何も記録しない。
+        public void DrawContentInstances(ReadOnlySpan<DrawingContentInstance2D> instances);
     }
 }
```

`DrawList2D.Count`は直接記録した命令の件数とし、新しい参照命令は1件として数える。内部では展開後の作業量と参照の深さを別に制限する。利用者へCPUページやGPU格納形式を公開しない。内容・外部資源・使用中frameの寿命は既存契約を維持し、借用画像を参照だけで延命できるとは扱わない。

参照の深さは64段までとし、展開後の作業量を事前に見積もる。多重配置は配置回数分を数え、整数overflowや準備予算を超える場合は展開前に拒否する。共有した内容を一度だけ描いて他の配置を省略しない。

### 事前計算済み内容の保持（追加提案）

命令列に対するCPU事前計算を、継続して使える不透明な内容として保持する。tileなどの利用側はその結果を参照配置できるが、辺や索引の形式を管理しない。本節の型とAPIは未実装の追加提案である。

保持するものは、命令の順序と依存、局所bounds、輪郭と曲線の分割階層、空間索引、strokeの接続情報、条件を満たす近似辺などである。近似、幅付きの展開、投影した候補には、それぞれ必要な精度・変換・styleの有効条件を持たせる。画面上の最終被覆や、そのframeの実行資源とは分ける。

参照配置だけを行う前節の例に対し、事前計算する場合は次のように使う。`content`は不変の命令列、`expectedScale`は親変換とDPIを含む物理倍率の想定、`cpuBudget`は予約済みのCPU容量とする。CPU compilerはdeviceを要求せず、呼出し側が既存実行器の容量内で呼ぶ。

```csharp
PrecomputedDrawingContent2D prepared = DrawingContentCompiler2D.Precompute(
    content,
    new DrawingContentPrecomputationOptions2D
    {
        ExpectedMaximumPhysicalScale = expectedScale,
        MaxCpuBytes = cpuBudget,
    },
    cancellationToken);

// 以降のframeも同じpreparedを使う。clipとGPU寿命は既存契約を維持する。
canvas.DrawContent(prepared, placement);
```

想定倍率は描画を制限する上限ではない。実際の行列から最大の物理拡大率を確認し、範囲外では不足する近似を更新してから描く。線幅の座標系、回転や非等方変換に依存する部品も条件を検査する。粗い形状で成功させず、最終描画の品質条件も緩めない。

内容を一部置換する場合は、旧結果を共有候補として渡せる。次の例は色などを変更した`replacement`を用い、Pathと関連条件が同じ部品を共有する。新しい結果は旧結果全体を連鎖的に保持しない。

```csharp
PrecomputedDrawingContent2D next = DrawingContentCompiler2D.Precompute(
    replacement, options, prepared, cancellationToken);
```

公開APIは次を追加する。CPU内容はGC所有とし、公開後に配列を書き換えたりpoolへ返したりする操作は設けない。

```diff
 namespace Lumyte.Graphics.Drawing2D
 {
+    public sealed record DrawingContentPrecomputationOptions2D
+    {
+        // 正の有限値。最終描画時にも有効条件を検査する。
+        public float ExpectedMaximumPhysicalScale { get; init; } = 1;
+        // 正のCPU概算容量。共有ownerを一度だけ数える。
+        public long MaxCpuBytes { get; init; } = 16 * 1024 * 1024;
+    }
+
+    public sealed class PrecomputedDrawingContent2D
+    {
+        public DrawList2D Content { get; }
+        public long EstimatedCpuBytes { get; }
+    }
+
+    public static class DrawingContentCompiler2D
+    {
+        // null・不正値は開始前に拒否。取消はOperationCanceledException。
+        // 対応外や予算超過はNotSupportedException。部分結果を公開しない。
+        public static PrecomputedDrawingContent2D Precompute(
+            DrawList2D content, DrawingContentPrecomputationOptions2D options,
+            CancellationToken cancellationToken = default);
+        public static PrecomputedDrawingContent2D Precompute(
+            DrawList2D content, DrawingContentPrecomputationOptions2D options,
+            PrecomputedDrawingContent2D reusable,
+            CancellationToken cancellationToken = default);
+        // 結果集合の共有CPU ownerを重複計上しない概算値。
+        public static long EstimateRetainedCpuBytes(
+            ReadOnlySpan<PrecomputedDrawingContent2D> contents);
+    }
+
+    public readonly record struct PrecomputedDrawingContentInstance2D(
+        PrecomputedDrawingContent2D Content, Matrix3x2 Transform);
+
     public abstract class DrawingCanvas2D
     {
+        // 通常の参照配置と同じ状態捕捉・順序・検証を適用する。
+        public void DrawContent(PrecomputedDrawingContent2D content);
+        public void DrawContent(PrecomputedDrawingContent2D content, Matrix3x2 transform);
+        public void DrawContentInstances(
+            ReadOnlySpan<PrecomputedDrawingContentInstance2D> instances);
     }
 }
```

rendererは解析済みの順序と依存を利用し、全命令を解析し直さない。方式固有の追加処理は登録されたrendererへ配送する。GPU資産は共有する形状部品のidentity、方式・shader、資源形式、device世代などで管理し、色の置換だけで不変の形状データを再転送しない。

CPU事前計算の完了はGPU常駐や転送完了を意味しない。GPU資産の初回生成・転送と先行準備はhostの準備・提出に従い、CPU compilerや利用側がqueueへ代理提出しない。保持参照はGPU常駐を固定せず、予算で破棄されたdevice資産はCPU結果から再生成する。

共有部品・構築予約・使用中frameを計上し、全倍率のvariantを無制限に保存しない。device喪失ではCPU結果を保持してdevice資産を更新する。借用画像などの外部資源は呼出し側の寿命契約を継続し、有効な資源を再提供するまで古い結び付けを使わない。

### 任意の最適化ヒント

利用側は不変パスの作成時に、繰り返し使うことと準備費用を重視することを伝えられる。ヒントは形状の意味や精度を下げる許可ではなく、rendererは無視できる。方式の名前、地図のタイルID、GPUの資源をヒントへ含めない。

以下は追加するAPIの利用例であり、`builder`は座標を追加済みの`PathBuilder2D`とする。

```csharp
Path2D road = builder.Build(
    PathOptimizationHints2D.ReuseGeometry
    | PathOptimizationHints2D.PreferLowPreparationCost);
```

`ReuseGeometry`は同じ不変パスの再描画を示す。`PreferLowPreparationCost`は配置や内容が頻繁に変わる用途を示し、内部の三角形化を禁止しない。未知のbitは`Build`が`ArgumentOutOfRangeException`で拒否し、既存の引数なし`Build()`はヒントなしのまま維持する。

最初の処理方式はstrokeの線分を幅付きの領域、丸い端点とjoinを円、角付きjoinを小さな三角形として扱う。これらのcoverageを一つのstroke内で和集合にしてpaintを一度適用する。従来方式が丸い部分を多角形へ近似するのに対し、円の判定は解析的に行い、既存の16点coverageサンプルを維持する。

CPUの派生strokeはrendererの資源所有者に保持し、8MiBの推定容量でLRU破棄する。キーはパスのidentity、stroke style、平行移動を除く変換、内部表現とし、paintや平行移動を含めない。容量を超える一件は保持せず描画し、保持による追加費用の上限とする。GPUバッチとこのCPU cacheの予算は独立して扱う。

### 正しさと方式の選択

方式は同じ公開入力の意味を保持し、境界の品質と対応条件を明示する。既定方式と明示的に選ぶ方式の接続は[GRAPHICS-0073の決定](GRAPHICS-0073-drawing2d-pipeline-components.md#決定)の責務に従う。

特に以下を維持する。

- 一つのstrokeの線分やjoinが重なる部分へ、paintを重複適用しない。
- 異なる半透明形状の描画順を保持する。
- NonZeroとEvenOdd、穴、自己交差、cap、join、miter limitを扱う。
- clip境界、半画素移動、反転、DPI変更でも宣言した精度を満たす。
- 不足するGPU機能や資源上限を準備時に報告し、不完全な画像で成功しない。

### 公開APIの差分

本提案では以下の既存APIのシグネチャを維持し、動的用途でメッシュを必須にしない。

```csharp
// namespace Lumyte.Graphics.Drawing2D
public void DrawingCanvas2D.FillPath(
    Path2D path, PaintGraph2D paint, FillRule2D rule = FillRule2D.NonZero);
public void DrawingCanvas2D.StrokePath(
    Path2D path, PaintGraph2D paint, StrokeStyle2D style);
public void DrawingCanvas2D.DrawMesh(Mesh2D mesh, PaintGraph2D paint);
public DrawingNodeId2D DrawingScene2D.Insert(
    DrawingNodeId2D parent, int index, DrawList2D content);
public void DrawingScene2D.SetTransform(DrawingNodeId2D node, Matrix3x2 transform);
public void DrawingScene2D.ReplaceContent(DrawingNodeId2D node, DrawList2D content);
```

上はメンバーの所属を示す宣言表記であり、コピーしてコンパイルするコードではない。パスやmeshは不変snapshotとして扱い、描画先と外部GPU画像の寿命、記録中の検査と失敗の契約を維持する。派生データの破棄や方式の切替で、入力の所有権を利用側から移さない。

追加する公開APIは以下のとおりである。

| 所属 | 追加する宣言 | 契約 |
| --- | --- | --- |
| `Lumyte.Graphics.Drawing2D` | `[Flags] public enum PathOptimizationHints2D` | `None = 0`、`ReuseGeometry = 1`、`PreferLowPreparationCost = 2` |
| `Path2D` | `public PathOptimizationHints2D OptimizationHints { get; }` | 作成時のヒントを読み取る。作成後は不変 |
| `PathBuilder2D` | `public Path2D Build(PathOptimizationHints2D optimizationHints)` | segmentsをコピーし、ヒントを検証する。既存の`Build()`も残す |
| `Path2D` | `public Rect2D ControlBounds { get; }` | 不変な端点・control点の保守的な局所bounds。空パスはdefault。作成時に計算し、近似精度や配置に依存しない |
| `Lumyte.Graphics.Drawing2D` | `public sealed class DrawingContentMemoryTracker2D` | 単一owner上でCPU内容の共有ownerを差分集計する。device資産やCLR heap全体は含めない |
| `DrawingContentMemoryTracker2D` | `public long EstimatedCpuBytes { get; }` | 登録中の内容の共有ownerを一度だけ数える概算 |
| `DrawingContentMemoryTracker2D` | `public void Add(PrecomputedDrawingContent2D content)` | 不変な内容を登録する。同じ内容の複数登録は参照数として数える。nullは拒否する |
| `DrawingContentMemoryTracker2D` | `public void Remove(PrecomputedDrawingContent2D content)` | 登録を一つ解除し、最終参照でownerのchargeを減らす。未登録はArgumentException |
| `DrawingContentMemoryTracker2D` | `public void Clear()` | 全登録を解除する。GPU使用権や外部画像の寿命は変更しない |

```csharp
var tracker = new DrawingContentMemoryTracker2D();
tracker.Add(prepared);
tracker.Add(prepared);
// 同じ内容を二度登録しても、EstimatedCpuBytesは二倍にならない。
tracker.Remove(prepared);
// まだ一つ登録が残るため、保持量は変わらない。
tracker.Clear();
// EstimatedCpuBytesは0になる。
```

`ControlBounds`は曲線の数学的に最小なboundsではない。control点由来の従来の判定を維持し、文字の採否と幾何解析の最適化を分ける。集計器は内容を登録中に強参照し、共有ownerの詳細を利用側へ公開しない。実行器の予約、内容以外のコンテナ、入力tileの費用は利用側が別に加算する。

`DrawingContentPrecomputationOptions2D`へ`public bool AllowDeferredGeometry { get; init; }`を追加する。既定はfalseで、従来の一括準備・容量不足の失敗を維持する。trueでは、原命令列・Pathの保持予算を満たす場合に、個別Pathの派生解析が予算や解析上限を超えた分をhost準備へ回せる。原入力の予算・深さ・作業量の検査、取消は省略しない。結果は全命令を持つ不変snapshotであり、途中の命令列を公開しない。

`PrecomputedDrawingContent2D`へ`public int DeferredPathCount { get; }`を追加し、hostへ回した一意のPath数を示す。rendererは未解析の形状を従来経路で正確に準備し、描画を省略したり精度を下げたりしない。CPU準備の完了は、すべての描画方式で実行可能である保証ではない。

```csharp
var options = new DrawingContentPrecomputationOptions2D
{
    MaxCpuBytes = 8 * 1024 * 1024,
    AllowDeferredGeometry = true,
};
var prepared = DrawingContentCompiler2D.Precompute(content, options);
canvas.DrawContent(prepared, placement);
// 原命令はすべて保持し、DeferredPathCountの分だけ必要なhost準備を残す。
```

## 検討した代替案

- 利用側がすべての動的形状をメッシュ化する案は、表現と近似精度を利用側へ固定し、地図以外にも同じ処理を要求するため採用しない。
- 内部の三角形生成も禁止する案は、GPUの通常のラスタライズやパッチ展開を使う方式まで排除するため採用しない。
- 現在のCPU三角形展開とfragment探索を唯一の方式とする案は、画面上の候補探索とCPU準備の両方を固定するため採用しない。
- 不変命令列を保存して全件Replayする案は、記録元の再解釈を減らせるが、命令のコピーと状態の再付与が残る。参照配置では内容の解析と今回の配置を分ける。
- 地図などの利用側へGPUの実行資産を公開する案は、device世代と使用中資源の寿命を利用側へ分散させる。公開する内容はCPU命令列、事前計算結果への不透明な参照、配置に限定する。
- パッチのGPU展開、境界をコンパクトに表す方式、compute中心の方式は、同じ入力契約で比較できる。対応環境と品質を含む測定前に一つへ固定しない。

## 結果と影響

利用側は形状と配置を記録し、Drawing2Dが内部アルゴリズムと再利用を管理する。内部の三角形化を変更しても、動的形状の記録APIを変更する必要がない。一方でDrawing2Dには派生データの依存条件、保持予算、実行ごとの借用と品質を検証する責務が増える。

静止と連続ドラッグの両方で、毎フレームの期限を満たすことを目標にする。検証では入力の配送頻度と完成フレームを分け、CPU準備、GPU実行、転送、割当量、再生成回数、保持容量を測る。平均値だけで採択せず、長いフレームと予算超過時の動作を確認する。

### 初期実装の範囲

初期実装ではCPUの輪郭・局所辺・BVHを共有し、GPU走査線の候補探索へ接続する。参照命令はページ化と保持シーンを通して維持する。既定rendererへの互換配送には変換済みleaf recordの生成が残り、GPU辺の変換variant、行タスクと提出もframe側に残る。事前計算の導入だけで全準備時間や60fpsを保証しない。

### 別途決定する事項

- 既定アルゴリズムと機能不足時の選択規則。
- 境界の画質基準、近似精度、ズーム時の再生成条件。
- オフライン生成メッシュの用途を型で強制する範囲と既存APIの移行。
- 保持予算の設定場所、共有単位、破棄順と予算不足時の性能契約。
