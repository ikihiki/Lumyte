# タイルごとに2D命令列を保持する設計

2026-12-06の設計と初期実装。タイルの取得・採用と、描画に使う不変の命令列の生成・配置を分ける。保存先は実行中のCPUメモリであり、ディスク保存や画像タイルへの変換は含めない。末尾に実装範囲と検証結果を記す。

## 推奨する構成

**データを受け取ったsourceタイルごとに、スタイルの描画パス別の不変な`DrawList2D`と、その事前計算結果を保持する。毎frameは事前計算済み内容への参照、変換、所有clipを並べる。** パスの座標はタイル内の基準座標に固定し、画面位置・カメラの倍率を焼き込まない。

```mermaid
flowchart LR
    A[採用したベクトルタイル] --> B[タイル内の不変パス]
    B --> C[スタイルの描画パス別 DrawList2D]
    C --> P[CPU事前計算結果と精度の有効条件]
    P --> D[参照と配置からなる frame 命令列]
    P --> R[deviceごとのGPU常駐資産]
    E[カメラ・可視集合・所有 clip] --> D
    F[全体で選択したラベル配置] --> D
    D --> G[Drawing2D の保持資産と実行計画]
    R --> G
    G --> H[GPU走査線などで毎frame描画]
```

地図側はタイルの意味と順序を決める。Drawing2D側は命令列のidentityを基に、辺・曲線近似・候補索引・GPU資産を保持する。MapsがGPUバッファや走査線の方式を指定する必要はない。

タイルは命令列を保存するだけでなく、汎用2Dの事前計算済み内容を参照する。CPU結果はtileとともに保持できる。GPU資産はその内容に関連付け、deviceごとにrendererが所有する。

## 現在との違い

現在の`MapSession.Record`はスタイル、タイル、featureを毎回走査する。`BuildPath`は表示時のtileサイズに応じて座標を作るため、ズームでPathの内容も変わる。既存の`DrawingCanvas2D.Replay`は子の全命令を走査して状態を付け替え、親の命令列へコピーする。

単にタイルの`DrawList2D`を保存して毎frame `Replay`しても、featureからの記録は減るが、全命令の展開と準備は残る。新しい参照配置命令を使い、子の命令配列をコピーしない。

| 処理 | 現在 | 提案 |
| --- | --- | --- |
| featureの選別と記録 | Record時に反復 | source世代と有効styleが変わったときに生成 |
| 座標 | 表示時のtileサイズをPathへ反映 | extentを基準座標へ正規化して固定 |
| frameの命令列 | 全feature・glyphの命令を並べる | タイルの各描画パスと文字の参照配置を並べる |
| 描画準備のidentity | 新しい命令列やPathの内容から再発見 | 子DrawListとPathの同じidentityを直接使う |
| GPU走査線の被覆 | 毎frame生成 | 毎frame生成 |

## 保存単位と描画順

キャッシュの主キーは、データ集合・schema・sourceタイルID・source revision／採用世代・スタイルの描画パスidentity・実際の評価結果・命令形式の版とする。URIだけやタイルIDだけでは内容を識別しない。同じtileのPathは複数の描画パスで共有する。

MapSession全体の`DisplayRevision`やカメラ位置を内容のキーへ含めない。既知のstyle値は値で比較し、共有paintやproviderはidentityと明示された版を使う。等価性を証明できない変更はその描画パスを保守的に置換する。順序は配置側で管理し、同じ内容のpassを並べ替えるだけで全tileを再構築しない。

概念上は次の情報を持つ。公開するMaps APIの型ではない。

```text
TileDrawingContent
  source identity / generation
  paths in a fixed tile-local coordinate system
  passes[]: style order, precomputed content reference, dependency key
  label candidates: source-local anchor/line, prepared text identity, priority
  owned resource references / accounted CPU bytes

TilePlacement
  content reference / pass index
  source-local-to-map transform
  viewport ownership rectangle / world copy
```

各passの事前計算済み内容は、元の`DrawList2D`、CPUの解析結果、必要な近似精度の条件を持つ。GPUのbufferやframe専用資源は公開しない。同じ内容を複数の配置で共有しても、CPU解析・GPUの不変データを複製しない。

## 事前計算する内容

事前計算は一律に「永久に使える結果」とせず、依存条件を持つ部品として保持する。

| 部品 | 保持する事前計算結果 | 再利用条件 |
| --- | --- | --- |
| 命令の解析 | 順序付きleaf範囲、資源依存、形状・paintの参照、局所bounds、実行区間のひな型 | 同じ不変内容と命令形式 |
| 面の形状 | 輪郭、曲線の単調区間、制御点のbounds、分割階層 | 元Pathが同じ |
| 空間索引 | 局所座標の2D区間索引、曲線・辺のbounds階層 | 同じ形状と、その索引が依存する近似 |
| 曲線の近似 | 許容誤差を満たす辺、辺に対する索引 | 実際の物理倍率が検証済みの範囲内 |
| stroke | 中心線、長さの局所累積、隣接関係、cap・joinの接続情報 | 同じPathと関連style。展開頂点や幅付きboundsは指標の座標系・変換も確認 |
| 文字 | 整形済みglyph列、字形の命令列、局所bounds、anchor・線上の候補 | 同じtext、font、整形条件、関連style |
| GPU用データ | 辺・制御点・索引・不変descriptor・形式変換結果 | 同じ事前計算済み内容、方式・shader、資源形式、device世代 |

文字の整形は既存のText層で行い、tileの文字候補がそのCPU結果を保持する。DrawingContentCompilerは整形済み字形から作った2D命令列を解析する。2D命令だけから元の文字列を再整形したり、Drawing2Dへfontの読込み責務を追加したりしない。

GPU走査線では、局所索引と条件付きの候補集合を持つ。小数移動の範囲を含む保守的な候補なら、その条件内で再利用できる。物理行番号へ固定した候補、整列済みの交差位置、最終被覆を任意の配置へ流用しない。回転・非等方変換で局所Y方向が画面のY方向と異なる場合も、2D索引または対応する投影索引を使う。

曲線の分割階層は形状側へ保持し、必要な精度の辺列を派生させる。事前計算の想定倍率を超えた場合は、その部分を細分化してから描く。事前計算の範囲外へズームできなくなる契約や、粗い辺のまま表示する契約にはしない。

近似には誤差の上限を記録し、rendererが要求する品質とも照合する。局所長さを画面上の長さとして使う場合も、非等方変換などの条件を確認する。倍率だけ一致しても、異なる座標系の長さや幅をそのまま使わない。

完成した画面上の行タスク、viewportとの交差、atlasの割当て、最終的なラベル衝突判定、被覆maskはframe側に残す。生成に使う索引やひな型は事前計算できるが、最終結果を同じものとして扱わない。

記録の実行順は、現行どおり**スタイルの描画パス→タイルの順序→featureの順序**とする。

```text
水域: tile A、tile B、tile C
道路の縁: tile A、tile B、tile C
道路の中心: tile A、tile B、tile C
地名: 全タイルの候補を既存の優先順で選択
```

タイルAの全レイヤー→タイルBの全レイヤーという実行順にはしない。上位の道路やラベルが別タイルの下位レイヤーに隠れるためである。透明描画、haloと文字、featureの順序を維持し、画像へまとめる合成グループも追加しない。

1命令・1glyphごとに独立したGPU passを作らない。参照配置をCPUで展開した命令コピーへ戻さず、Drawing2Dが順序付きの実行区間を作る。同じ内容のGPU資産と、そのframeのbatch・descriptorを別に持つ。参照をまたぐ統合は互換な連続区間だけとし、透明描画の順序を変えない。既存sceneノード間の統合規則は変更しない。

## 座標、線幅、ズーム

各sourceタイルのPathを512×512の基準座標へ正規化する。元のlayerごとのextentを生成時に使う。512は局所単位で、表示pixel数ではない。タイルの境界を越えたbuffer付き座標も保存する。

パン・ズームでは、その座標からviewportへの変換を配置へ渡す。倍率はsourceの表示サイズを512で割った値で、ownerのtileサイズとは区別する。世界座標とカメラとの差をdoubleで求めてから、局所的な変換をfloatへ落とす。地球全体の大きなfloat座標を全頂点へ焼き込まない。

**ズーム倍率を変換にするだけでは、道路の線幅も拡大する。** 道路には、中心線をtileの配置先へ変換した後、線幅を配置先の論理単位で評価する汎用のstroke指定を追加する。cap・joinもその中心線から評価し、MiterLimitは無次元値のままにする。その後で親UIの変換とDPIを適用し、UI全体の拡大縮小や非等方変換は従来どおり反映する。既存の局所座標で幅を指定する方式は既定値として残す。

ズームによるstyle ruleの境界通過や色・線幅の変化は、評価結果を比較して必要な描画パスだけ置換する。将来連続値のstyleを導入する場合も、整数zoomへの丸めで見た目を変えない。Camera.Zoomそのものを全命令列のキーへ加えない。

CPU命令列はズームでも保持できるが、曲線近似やstrokeの派生形状まで無条件に保持できるわけではない。Drawing2Dが物理pixelでの誤差と現在の変換を確認し、精度が不足する派生データを再構築する。CPU命令の保持とGPU準備の省略を区別する。

## 所有clipと親タイルの代替表示

同じsource命令列を、複数のworld copyや子tileの代替表示で共有する。sourceと表示領域のownerは別の情報である。子tileへの切り替えでsource全体を二重描画しない。

所有clipは各配置に持たせる。隣接境界の端点は同じ計算結果を共有し、既存の`ClipOwnershipRect`と同じ、変換後の半開矩形にpixel中心が入る側がそのpixelの全サンプルを所有する契約を守る。UI外周のAA clipは別に交差する。buffer付き形状をsourceの矩形で切り落とさない。

所有clipの回転・shearは現行契約の対応外である。地図の回転機能を暗黙に追加しない。対応外の変換は既存どおり明示的に失敗させる。

## 文字・記号と特殊な描画

文字の候補はtileごとに保持するが、採用済みの配置をtile内で確定しない。隣接タイルを含む衝突、優先順位、viewportへの出入りは全体で評価する。候補の順序と`MaxLabelCandidates`、`MaxLabels`を維持する。

- 水平の文字は整形済みlayoutから局所座標の命令列を一度作り、採用した文字ごとに参照配置する。zoomで字形自体を拡大せず、画面の論理pixelで配置する。
- 道路沿いの文字はglyphの命令列とsourceの線を保持する。曲線に沿うglyphの位置・角度は必要に応じて更新し、配置配列としてまとめて渡す。文字数に比例する配置更新は残る。
- haloとfillの順序は現行の各ラベルの順序を守る。すべてのhaloを一括で先に描く変更は行わない。
- 点の円や記号は、tile内のanchorを投影し、半径や大きさは画面の論理pixelで配置する。通常のFillCircleをtileの拡大変換にそのまま乗せない。
- 既存のdashは論理pixelの間隔とsource線の起点を保つ。初期実装では従来の正確な記録経路へ残し、zoom時の再生成を許す。
- 現在の非単色paintは論理pixelの座標を持つ。tile変換でpaintまで動かして意味を変えず、初期実装では従来経路へ残す。paint座標系を明示する汎用契約は別の設計判断とする。

特殊な描画も元のスタイル位置に記録し、未対応の保持方式を理由に描画を省略しない。solidな面・通常の道路と、文字の局所命令列から保持を適用する。

## Drawing2Dの公開API案

以下は追加提案であり、現在は呼び出せない。Maps以外の図形・UIにも使えるAPIとする。

```csharp
namespace Lumyte.Graphics.Drawing2D;

public enum StrokeMetricSpace2D
{
    Local = 0,
    ContentParent = 1,
}

public sealed record StrokeStyle2D
{
    public StrokeMetricSpace2D MetricSpace { get; init; } = StrokeMetricSpace2D.Local;
    // Width、Cap、Join、MiterLimitは既存のメンバーを継続する。
}

public readonly record struct DrawingContentInstance2D(
    DrawList2D Content,
    Matrix3x2 Transform);

// 既存のDrawingCanvas2Dに追加するメソッド。
public void DrawContent(DrawList2D content);
public void DrawContent(DrawList2D content, Matrix3x2 transform);
public void DrawContentInstances(ReadOnlySpan<DrawingContentInstance2D> instances);
```

### 事前計算済み内容を明示的に持つAPI

追加する`PrecomputedDrawingContent2D`は、元の命令列を含むCPU結果の不透明な参照とする。Mapsは結果を保存して配置できるが、索引やGPUの格納形式を管理しない。以下も未実装のAPI案である。

```csharp
public sealed record DrawingContentPrecomputationOptions2D
{
    // 内容の局所1単位が、物理pixelで最大どれくらいになるかの想定。
    public float ExpectedMaximumPhysicalScale { get; init; } = 1;
    public long MaxCpuBytes { get; init; } = 16 * 1024 * 1024;
}

public static class DrawingContentCompiler2D
{
    public static PrecomputedDrawingContent2D Precompute(
        DrawList2D content,
        DrawingContentPrecomputationOptions2D options,
        CancellationToken cancellationToken = default);
    public static PrecomputedDrawingContent2D Precompute(
        DrawList2D content,
        DrawingContentPrecomputationOptions2D options,
        PrecomputedDrawingContent2D reusable,
        CancellationToken cancellationToken = default);
    public static long EstimateRetainedCpuBytes(
        ReadOnlySpan<PrecomputedDrawingContent2D> contents);
}

public sealed class PrecomputedDrawingContent2D
{
    public DrawList2D Content { get; }
    public long EstimatedCpuBytes { get; }
}

// 既存案へ加えるoverload。通常のDrawList2D入力も維持する。
public void DrawContent(PrecomputedDrawingContent2D content);
public void DrawContent(PrecomputedDrawingContent2D content, Matrix3x2 transform);
public readonly record struct PrecomputedDrawingContentInstance2D(
    PrecomputedDrawingContent2D Content,
    Matrix3x2 Transform);
public void DrawContentInstances(ReadOnlySpan<PrecomputedDrawingContentInstance2D> instances);
```

`Precompute`はCPUだけで動作する。呼出し元が既存の実行器へ載せ、DrawListの参照先も含めて依存を解析する。GPU deviceや描画先は要求せず、GPU提出や画像生成はしない。`ExpectedMaximumPhysicalScale`は正の有限値、`MaxCpuBytes`は正の値とし、不正な入力は開始前に拒否する。型と名前は提案であり、既存の1frame用`PreparedDraw2D`とは別物である。

想定倍率は近似を事前計算するためのヒントとする。実際の倍率は親UIとDPIも含む行列から求め、最大特異値による拡大率で判定する。各部品は内容・style・近似精度・対応する変換の有効条件を持つ。線幅を配置先で評価するstrokeは、局所線幅の展開結果と同じ条件では再利用しない。最終描画の品質条件を緩める許可にはしない。

結果は全体が完成してから返す。取消では`OperationCanceledException`、予算や対応外の内容では`NotSupportedException`を返し、部分的な結果を公開しない。Map側では保持不能として直接記録へ戻せる。CPU snapshotはGC所有とし、公開後に呼出し元が配列を編集する操作や、CPU配列をpoolへ返すDisposeは公開しない。

`reusable`を渡した場合は、同じPathと依存条件を持つ部品を共有する。色を変えただけで辺・曲線階層まで再計算しない。新しい結果は旧結果全体への連鎖参照を持たず、必要な部品だけを共有する。グローバルな無制限cacheは作らない。

`EstimatedCpuBytes`は一つの結果から到達するCPU内容の概算で、`EstimateRetainedCpuBytes`は結果集合の共有ownerを一度だけ数える。Mapsはこの値と自身の追加コンテナ・構築予約を合わせて計上する。内部の索引配列やGPUの格納形式は公開しない。

```csharp
// tileの命令列ができた後、Recordの外で実行する。
PrecomputedDrawingContent2D prepared = DrawingContentCompiler2D.Precompute(
    roadsPass,
    new DrawingContentPrecomputationOptions2D
    {
        ExpectedMaximumPhysicalScale = expectedScale,
        MaxCpuBytes = availableTileDrawingBytes,
    },
    cancellationToken);

// tileがpreparedを保持する。各frameは同じ結果を参照する。
frameCanvas.DrawContent(prepared, tileToViewport);
```

`expectedScale`は事前計算する範囲の想定、`availableTileDrawingBytes`は予約済みのCPU予算とする。clip・GPU frame寿命は通常の参照配置と同じ契約を適用する。事前計算済みの参照を渡した場合、rendererはその解析結果を利用し、再び元の命令全件の解析から始めない。方式固有の追加計算や、条件外の精度更新は別に計上する。

GPU資産は事前計算済み内容へ関連付けてrendererが管理する。初回のhost側準備で不変データをuploadし、その後は条件が一致する間再利用する。CPU事前計算の完了はGPUへの転送完了を意味しない。GPUへの先行転送を行う場合もhostの資源準備・提出に組み込み、MapsやCPU compilerからqueueへ提出しない。GPU先行転送を要求する公開APIはこの段階では追加しない。

事前計算済み内容への参照は、GPU常駐を永久に固定するpinではない。deviceのcache予算で追い出された場合は、その内容から再uploadする。同じCPU結果を別rendererで使うときは、各device・方式の資産を別に作る。

### 参照配置の共通契約

`DrawContent`は現在のtransform・clipを捕捉した参照命令を1件追加する。子の命令はコピーしない。transform引数を省略した場合の配置はidentityとする。内容内の変換に明示した配置、親canvasの変換を順に合成し、親のclipは配置の変換で動かさない。呼出し後のcanvas状態は変えない。

`ContentParent`の線幅は、現在のDrawListから直近の参照配置の親へ写した座標で評価する。子の記録済み変換と明示した配置は中心線へ作用し、線幅には作用しない。親canvasの変換は中心線と幅の両方に作用する。直接準備する最上位DrawListでは外側の配置をidentityとみなす。この境界を維持するため、tile変換は親canvasへConcatせず、DrawContentのtransform引数で渡す。

`DrawContentInstances`は同じ規則でinstanceを渡された順に描く。instance配列は記録時にコピーし、呼出し元のSpanを保持しない。ContentとTransformは記録前に検証し、一件の不正で全体を追加しない。空配列は何も記録しない。GPU資産は同じ内容で共有し、順序を守れる連続区間だけをまとめる。

```csharp
// 生成時。roadsはtile内の基準座標を持つ不変Path。
var tileCanvas = new Canvas2D();
tileCanvas.Begin();
tileCanvas.StrokePath(roads, roadPaint, new StrokeStyle2D
{
    Width = 3,
    MetricSpace = StrokeMetricSpace2D.ContentParent,
});
DrawList2D roadsPass = tileCanvas.End();

// 各frame。同じroadsPassを使い、所有境界と配置だけ変更する。
frameCanvas.Save();
try
{
    frameCanvas.ClipOwnershipRect(ownerMinimum, ownerMaximum);
    frameCanvas.DrawContent(roadsPass, tileToViewport);
}
finally
{
    frameCanvas.Restore();
}
```

上の例は初期化済みのpaint・canvasと計算済みの配置を使う。GPU準備・提出・完了待ち・資源解放は既存hostの契約に従う。参照は合成のためのoffscreen画像やgroup opacityを作らず、元の命令と同じSrcOverの順序で実行する。

`DrawList2D.Count`は直接記録した命令の件数とし、参照命令は1件と数える。内部では別に展開後の作業量を集計し、深い参照や同一内容の指数的な多重配置を予算で制限する。immutableな既存内容を参照する有向非循環グラフとし、子の公開ページ編集APIは追加しない。独自rendererの登録はleaf命令で従来どおり尊重し、対応しない保持方法は正しい既存経路へ戻す。

独自rendererが保持だけに非対応なら、そのrendererで毎回準備する。新しい線幅の意味自体に非対応の場合は明示的に拒否し、標準rendererへ黙って差し替えない。既存の`Local`入力は従来どおり配送する。

初期の参照深さは64段までとする。内容ごとの展開後件数と深さを共有し、繰り返し配置は作業量として配置回数分を数える。整数のoverflowやprepare予算を超える見積りは展開前に拒否し、共有参照の重複排除で描画自体を省略しない。

## Drawing2Dの準備処理で必要な変更

参照命令を受け取った後に`Materialize`や全件`Replay`へ戻す経路は、保持方式の成功とは扱わない。既存の型別rendererへの配送は保ち、次の三つを分ける。

| 段階 | 内容と再利用条件 |
| --- | --- |
| 内容の解析 | DrawListのidentityごとに命令の順序、leaf範囲、Path・paint依存、局所boundsを保持する。配置更新で全leafのhashや比較を繰り返さない |
| deviceの形状資産 | 内容内の形状identity、必要な線の指標、近似精度、方式、device世代で保持する。平行移動やそのframeのclipを不変の辺データへ焼き込まない |
| frameの実行計画 | 配置、親clip、可視範囲、所有境界、描画順、atlasと行タスクを作る。GPU使用中の資産は上書きしない |

device資産のキーは事前計算済み内容全体だけでなく、共有する形状部品のidentityも使う。新しいpaintの内容へ置換しても、同じ形状のGPUデータを再転送する必要はない。描画先の寸法・clip・色・配置は、実際に依存するframeデータへ分ける。

`ContentParent`のstrokeでは、中心線を配置先へ写す行列と、その配置先から描画先へ写す行列を分けて渡す。親UIの変形を打ち消す逆倍率をMapsで各featureへ書き戻さない。幅・joinの評価に依存する派生資産には、この座標系もキーへ含める。

既存GPU走査線に接続する最初の段階では、保持した辺と候補索引を直接参照する。CPUでの行タスク作成はまだ残る。将来それをGPUへ移す場合も、Mapsの命令列や公開入力を変えず、Drawing2D内部の最適化として行う。参照配置だけで今回の候補作成時間まで消えるとは扱わない。

## 構築・差し替え・寿命

tileの採用後、styleと入力世代を固定した構築要求を作る。CPU構築は既存の実行器の容量内で行い、Recordで大量の命令生成や待機を始めない。生成途中の命令列を公開せず、owner上のAdvanceで世代を照合して完了した描画パスをまとめて採用する。遅れて完了した古い世代は採用しない。

構築中は入力leaseと出力見積りを保持し、完了キューにも上限を置く。独立の無制限Taskや常設worker poolは追加しない。中止・失敗時は部分出力と入力leaseを解放する。

構築中は同じデータ世代・styleの完成版を使う。使える完成版がなければ、採用済みデータを従来経路で直接記録する。データ自体が未取得なら、既存の同内容の親タイル代替表示を使う。初回生成やcache不足で空白へ変えない。

styleを変更する場合はframe境界で有効なstyle世代を一括変更する。未構築のtileは新styleで直接記録し、タイルごとに新旧styleを混在させない。旧styleを使用中のGPU frameは完了まで保持する。二世代分が保持予算へ収まることを前提にしない。資源不足・構築失敗は診断へ残す。

MapsはCPU内容とtileのleaseを持ち、Drawing2Dはdeviceごとの派生資産を持つ。GPU frameが借用した内容・資源は、tileの退役やcache追い出し後も使用完了まで有効にする。古いcommand buffer、PreparedDraw、frame専用RenderGraph handleは保持しない。device喪失後はCPU由来の形状からGPU資産を再生成する。借用した画像viewなどはCPU参照だけでは復旧できず、呼出し側が有効な資源を再提供する。古いviewを別deviceで使い回さない。

画像資源の列挙、世代検査、ownerの計上も子の命令列までたどる。同じ内容の複数配置で資源の所有を重複して数えたり、親の直接命令だけを見て子の画像を解放したりしない。

命令列と文字候補は必要なCPUデータを不変のsnapshotとして所有する。元タイルの配列を共有する実装では、その配列を持つleaseも保持・計上する。cacheはsessionのtile entryへ関連付け、entry退役時にsessionの参照を外す。読取りやGPU frameが保持した使用権は別に完了させる。

## 予算と無効化

Mapsの公開APIは`MapSession.Record(canvas)`を維持する。設定には`MapSessionOptions.MaxRetainedDrawingCpuBytes`を64 MiB既定で追加する案とする。この予算に命令列、CPUの事前計算結果と構築予約を含める。0は保持を無効にして正しい従来記録へ戻す。負数は拒否する。decoded tileの`MaxResidentCpuBytes`、そのframeの`MaxRecordingCpuBytes`、Drawing2Dのdevice資産予算とは別に計上する。

命令、Path、文字候補、CPUの派生部品、参照コンテナは同じownerの共有分を重複計上せず、構築中・公開済み・退役待ちを数える。使用中の内容を解放せず、未使用から追い出す。1tileの保持が予算へ入らない場合は従来記録へ戻し、再構築を毎frame繰り返す失敗ループにしない。画面外のtileで、元データの保持までGPU cacheに決めさせない。rendererが保持する追加のCPU派生variantも、その資産予算へ計上する。

1tileの全倍率に対する事前計算を無制限に保存しない。基準となるCPU結果を保持し、必要になった精度の部品だけを予算内で共有・置換する。精度が不足する結果を採用して、再計算を省くことはしない。

| 変更 | CPU命令列 | frameとDrawing2Dの更新 |
| --- | --- | --- |
| 静止して再描画 | 保持 | 今回の実行・同期 |
| パン | 保持 | 可視集合、配置、所有clip、候補の選択、被覆 |
| 同じsource zoom内の拡大縮小 | 同じstyleなら保持 | 変換、線幅の評価、精度に依存する派生資産 |
| source zoomの切り替え | 新source分を追加 | 代替表示の所有領域と可視集合 |
| 同じsourceのrevision更新 | 変更tileを置換 | そのtileの派生資産と依存ラベル候補 |
| paint・線幅の変更 | 該当描画パスだけ置換しPath共有 | 属性と実際に依存する派生資産 |
| styleの順序変更 | 内容が同じなら共有 | 参照の実行順と文字の優先順位 |
| viewport・DPI変更 | 原則保持 | clip、配置、物理精度、文字選択 |
| device喪失 | 保持 | device資産を再生成 |

## 期待する効果と確認条件

パン時のCPU作業は、全featureの記録・命令コピー・形状の内容比較から、可視tileの描画パス参照とラベル配置の更新へ移る。静的形状のfingerprintによる再発見も不要になる。一方、見えるものの走査、ラベル衝突、行タスク、GPU被覆、提出は残るため、frame全体が変更tile数だけに比例するとは保証しない。

直近の[保持の計測](../performance/drawing2d-gpu-scanline-retention.md)では、パンのCPU準備が約63 ms残る。命令列の保存だけでこの全量が消えるとは見積もらない。新しいFPSやms値は実装後に測る。

実装時には、次を同一入力の直接記録・Replay・参照配置で比較する。

1. パン・ズームで新しいPathとleaf命令が生成されない範囲、CPUの割当量、命令内容のhash／比較回数を確認する。
2. 多レイヤー・半透明面・道路の縁と中心・haloと文字の順序を全画素で確認する。
3. 隣接境界、小数パン、DPI変更、world copy、親子代替表示で重複・隙間・線幅変化を確認する。
4. 境界をまたぐ文字の衝突・優先順位、沿線文字、未整形の名前が従来と同じ規則になることを確認する。
5. source更新・style切り替え・予算超過・構築取消・device喪失・GPU使用中の退役を確認する。
6. GPU転送、候補索引の再構築、batch数、dispatch数、CPU準備と実GPU時間を分離する。cold時とwarm時、長いframe、cache追い出しも測る。

比較用rendererと統計も参照命令へ対応させる。直接の`Commands.OfType<FillPathCommand2D>()`だけを数える検査では、子の命令を見落とす。同じ採用データ・style・カメラで直接記録した独立の参照画像を用意し、保持の有無で実際のleaf件数と画素を照合する。

事前計算については、元の命令列と事前計算済み内容の画素一致、想定倍率内での再計算回数、範囲外での精度更新、色の置換での部品共有、取消・予算超過時の予約解放も確認する。CPU事前計算時間、初回のhost準備、warm時の準備、CPU部品の再利用・更新数、GPU転送、常駐量を分けて記録する。

最初の実装対象は、汎用の参照配置、配置先基準のstroke、solidなtile描画パス、全体で選ぶ文字配置とする。dashや非単色paintの保持拡張は、従来の意味を維持できる契約を確定してから追加する。

## 初期実装の範囲

`Canvas2D.DrawContent`と`DrawContentInstances`は、直接命令をコピーせず不変の子を参照する。`Count`は直接命令数、`Commands`は互換用の順序付きleafビューとなる。ページ化、保持シーン、画像資源の所有も参照グラフをたどる。最大深さ64、参照訪問を含む展開作業量100万で入力を制限する。

`DrawingContentCompiler2D.Precompute`はCPUだけで輪郭近似、局所辺、二次元BVH、精度の有効条件を作る。再利用元を渡すと同じPathの部品を共有する。`ExpectedMaximumPhysicalScale`を超える実変換では精度不足の部品を使わず、従来の準備へ戻す。GPU走査線の候補探索は局所BVHを参照し、新倍率でも事前計算済み形状のsegment hashとbounds再走査を省く。変換した辺のGPU配置、行タスク、被覆計算は残る。

Mapsはsource tileとsolid描画パスごとに、512基準座標の命令列を構築する。道路幅には`StrokeMetricSpace2D.ContentParent`を指定する。文字は既存の全体衝突判定の後で、完成した文字列、または沿線文字のglyph参照を配置する。文字列のhalo→fill順は維持する。point circle、dash、非単色paintは従来経路を使う。

CPU構築は`ResourceManager.ExecuteCpuWorkAsync<MapTileContent>`から登録済み実行器へ渡す。独立poolや無制限Taskは追加しない。最大同時構築数は2と`MaxInFlightTiles`の小さい方で、1件の予約上限は16 MiB。完成は`Advance`で採用する。入力leaseは実際の完了まで保持し、style変更で古い仕事を取消し、終了時に全仕事を待つ。独自実行器が`StreamAsync`に未対応なら診断を残し、直接記録を続ける。

`MaxRetainedDrawingCpuBytes`は既定64 MiBで、共有ownerの推定値と構築予約を計上する。これはCLR heap全体の厳密な上限ではない。hostが借用中の過去frame、decoded tile、rendererの派生資産はそれぞれの寿命と予算で管理する。容量不足では描画を続け、同じ予約で失敗した構築を毎frame再試行しない。

GPU fill方式は構造体の配置列から子のfillを準備する。一方、既定rendererと独自rendererへの互換配送には、leafの変換済みcommand recordや型別配列の生成が残る。線幅の非等方変換にはPathの変換も残る。全rendererでCPU準備がtile数だけになる実装ではなく、GPU常駐辺の倍率間共有と互換配送の割当削減は今後の改善対象である。

### 確認した動作

CPUでは参照の不変性、命令順、並行読取り、予算、精度範囲、Path共有、画像の子孫参照、構築の取消・終了待ちを検証する。容量不足の再試行判定は、session全体の空きではなく実際の1件の予約上限で比較する。

GPUでは独立して直接記録した入力と比較する。DPI 1・2、親UIの非等方変換、clip、配置先基準の道路幅、保持シーン、異なるextentの隣接tile、半透明面と道路の複数passで画素一致を確認した。全fill方式で穴・自己交差・曲線・入れ子参照も確認し、曲線は従来の1/16被覆許容値を使う。

サンプルの`--drawing-content-profile <output.json>`は構築待ちの後に`MapSession.Record`だけの時間・割当量・直接命令数・leaf数を記録する。`--drawing-cpu-bytes 0`で保持を無効にして同じ操作を比較できる。これはGPU準備やFPSの測定ではない。構築待ちの上限で未完了なら`PendingDrawingBuilds`も結果へ残す。

### 実地図の確認（2026-12-06）

OpenFreeMapの`20261122_124456_pt`、Tokyo、Dense、1024×768、日本語フォントで、12/12 tile、324 labelを表示した。準備後は152件の内容を保持し、推定CPU使用量は66,863,824 bytes、構築中0件、予約0 bytesだった。64 MiBへ収まらない描画パスには直接記録を使う。最後の容量不足診断は履歴として残る。

各32回の`MapSession.Record`平均は静止23.15 ms、パン23.26 ms、ズーム22.58 ms。割当は約13.09 MB/回だった。静止時の直接命令は1,323、子を含むleafは20,566で、参照による件数減少と元の描画量を区別している。この値にはGPU準備と実行を含まず、60fpsには未達である。

保持なしの別プロセスでも取得と描画を確認した。ただしlive sampleの名前catalogは最初の4,096件を使うため、到着順で324件と326件の差が出た。この二つのlive captureを厳密な同一入力の速度・画素比較としては扱わない。画素の正しさは、固定入力を直接記録したGPU回帰テストで確認する。

## CPU準備の改善案と実装状況

GPU走査線のlive計測では、ドラッグ時にUI保持シーン・地図・ラベルの再記録が平均28.2 ms、renderer準備が25.2 msだった。後者のうち候補・行taskが10.4 ms、共通道路等が3.4 ms。静止時はUI保持シーン更新が0.03 msまで下がる一方、renderer準備が20.2 ms残った。これを根拠に、MAPの意味処理と2Dの描画準備を次の責務で改善する。以下は提案であり、削減時間や公開APIの追加はまだ確定しない。

### MAP側で改善するもの

| 対象 | 現在残る作業 | 改善案・保持する情報 |
| --- | --- | --- |
| 文字のbounds | `OutlineBounds`がglyphの全segmentを走査し、水平文字でもglyph配置配列を作る | glyphの局所bounds、文字列全体のbounds、glyph中心を保持する。水平文字は文字列boundsの平行移動で先に棄却し、配列を作らず内容参照を配置する |
| 道路に沿う文字 | 全道路の画面座標配列、長さ、接線、各glyph位置を繰り返し作る | source座標の点列、segment長・累積長、polygon内のanchorを保持する。長さとviewportで先に棄却し、採用候補だけを投影する。線上の位置は累積長の二分探索で求める |
| 衝突判定 | 候補ごとに既採用の全矩形を`Any`で調べる | frame内の矩形をgridで索引化し、重なるcellの矩形だけを同じAABB式で判定する。cell用コンテナと重複検査の印は再利用する |
| 対象選別・記録予算 | 描画pass×tile×layer×featureをpreflightとRecordの両方で走査し、道路長も再計算する | tile×styleごとの対象feature列とラベル候補列、頂点数、候補数、保持のない場合の記録費用を事前計算する。frameではcopy数と倍率に依存する上限を計算する |
| CPU保持量・追い出し | 追加や追い出しで全内容の共有ownerを再集計する | 追加・削除したownerの参照数とbytesだけを更新する。LRUも全件sortを避ける。共有ownerの詳細は2D側の集計器が管理し、MAPは内容の登録・解除と予約を管理する |

文字の局所boundsは汎用形状の情報として2D側で保持し、MAPは文字列のunionや配置・衝突用の情報を持つ。最初の置換では現在の`OutlineBounds`と同じcontrol点由来のboundsを使う。よりtightな曲線boundsへ同時に変更すると、衝突判定と文字の採否まで変わるため、別の変更として評価する。

ラベル候補はsource、style、整形済みlayoutの世代に対応する不変snapshotとする。候補には元featureとpathの順序、anchor、累積長への参照、layout、記録費用を持たせる。構築は既存実行器へ配送し、owner上で世代を照合して採用する。font engineの整形処理を無条件に別threadへ動かす設計ではない。

衝突判定の最終結果はタイル内に固定しない。globalなpass→tile→feature→repeat→world copyの順序を維持し、`AvoidCollisions=false`で採用した矩形も後続の判定用gridへ登録する。大きすぎる矩形は上限付きの別リストへ入れ、cellを無制限に増やさない。同倍率のパンでもviewportへ入る高優先度の候補が採否を変えるため、採用済みの文字だけを平行移動する方式にはしない。

大きなtile描画passが1件の構築予算へ入らない問題には、tile内部をfeature順の連続blockへ分けて保持する余地がある。これにより一部の保持不能でpass全体が直接記録へ戻ることを減らせる。穴や自己交差を持つ一つのfeatureを単純に分断する変更は含めず、source tileの所有clipと元の合成順を維持する。まず上表の重複作業を除いた後に効果を測る。

### Drawing2D側で改善するもの

| 対象 | 現在残る作業 | 改善案 |
| --- | --- | --- |
| 静止時の再準備 | previewの全体変更判定が毎frame trueで、新しいDrawListがrenderer全体の再準備につながる | 最初にnode・内容identity・変換・clipのどの比較が不一致かを記録する。内容、配置、clip、描画先条件を分けて無効化し、変更のない内容の解析と実行計画を保持する |
| 行taskの構築 | Pathごとの`SortedDictionary`とListを作り、`FlushScanlineBatch`で`GetRange`→別List→元dataへの追加コピーをする | 候補数の2冪classを固定bucketで数え、必要容量を予約して最終配置先へ一度だけ書く。中間配列・Listと元taskの二重保持をなくす |
| 平行移動時の行 | 候補辺を保持していても、全行のdescriptor・batchを組み直す | 形状・線形変換別の局所行候補、連続行範囲、batch内の並びを保持する。移動量・clip・atlas配置はinstance情報へ分け、変わる行範囲と属性だけ更新する |
| 参照命令の準備 | root更新で射影用run・stateが作り直され、共通道路側には解決済みcommandと新しいDrawListを渡す | 不変な子の型別命令範囲・順序・依存を一度解析し、frameはinstanceの変換とclipを参照する。全leafのrecord複製や内容の再比較を減らす |
| buffer・binding | 新しいdata列と実行計画に対応した資源の準備が残る | 容量内のframe用領域とbindingを再利用し、変更範囲だけ書き込む。in-flight frameと共有する領域は完了確認付きのring／pageで管理する |
| 形状cacheの容量超過 | 上限を超えると次の更新でcache全体を破棄する | まず全破棄回数と再生成数を測る。問題がある場合は局所pageの追い出しへ置換し、影響する実行計画だけを無効化する |

最初の変更判定はsampleとUIの受渡し境界も対象とする。現hostはsnapshot全体のRevisionに0を渡しているため、それだけをcache keyにしてはいけない。既存entryの内容とpropertyの世代、外側の変換・clip、device世代、DPIと描画先の寸法・formatを区別する。描画先textureの持ち替えだけでは形状を捨てない。小さなUI overlayの変更で地図全体を再解析する構造も避ける。

行taskの保持は、候補集合を保持する現在の`GetRow`の次の段階である。小数パンでは正確なsample位置の辺判定を維持し、整数パンでは今回の可視行範囲を切り出す。clipを元の辺へ焼き込まない。fillとstrokeが交互に現れる境界を越えてtaskをまとめず、GPU被覆計算後のresolve順も元のpainter orderに保つ。

### 再利用と再評価の境界

| 変更 | 保持できるもの | frame側で再評価するもの |
| --- | --- | --- |
| 静止 | 候補、文字bounds、形状、行task、解析済み実行計画 | 描画先の使用権、提出・同期とGPU被覆 |
| 同倍率のパン | 候補とbounds、道路累積長、glyphの相対配置、局所辺と局所行候補 | 可視集合、所有clip、文字の全体衝突、行範囲・配置 |
| ズーム・DPI変更 | 元の形状、source道路情報、局所bounds | glyphの線上位置、repeat数、衝突、線幅の評価、行候補の線形変換variantと近似精度 |
| source・style・layout更新 | 依存しないtile・pass・形状 | 依存する候補、費用見積り、実行計画だけ置換 |

MAPは走査線の辺・GPU bufferを所有しない。2Dは地図のラベル優先順位やsource tileの取得を判断しない。既存の形状入力と参照配置を保ち、描画頻度、16 sample、fill rule、cap・joinの意味を維持する。

### 進める順序と確認条件

1. 静止時の変更判定の不一致を特定し、変更のない内容で準備をやり直さない。まず解析・行task・共通準備の再実行回数を確認する。
2. glyphと文字列のbounds保持、水平文字の配列生成削減、CPU ownerの差分集計を入れる。変更範囲が小さく、再走査と割当を直接減らせる。
3. 行taskの中間コピーとList／dictionaryの作り直しを除く。同時にラベル衝突のgridを導入し、各変更を独立した同一入力比較で評価する。
4. sourceのラベル候補・道路累積長・記録費用の事前計算を接続し、frameの全feature／全頂点走査を減らす。
5. 平行移動の実行計画・行範囲の部分更新へ進む。必要性を計測してからcacheのpage化やGPU側task生成を検討する。

採用条件は、固定したtile・style・layout・入力列で、文字候補の順序と採否、描画順と画素、予算・取消・寿命が従来経路と一致すること。小数パン、repeat閾値、衝突矩形の接触、tile境界、world copy、親tile代替、DPI変更を含める。道路長の計算順序を変える場合も、丸めによるrepeat数の差を確認する。CPU工程の中央値・p95、割当bytes、GC停止、cache hit／更新数を記録し、GPU時間と提出待ちは別に測る。現在の28.2 msと25.2 msの全量が削除可能という見積りはしない。

### 実装したCPU準備の改善（2026-12-06）

MAP側はglyphの`Path2D.ControlBounds`と文字列の局所boundsを保持し、水平文字が採用されるまで配置配列を作らない。沿線文字のboundsも一時的な四隅配列を作らず評価する。衝突判定は64 logical pixelのgridで候補を絞り、元のgreedy順と厳密な矩形交差を保つ。境界に接する矩形、大きな矩形、衝突回避を指定しない先行文字も従来と同じ結果になる。

記録費用とlabel候補はsource tile・style pass・現在zoomごとに保持する。候補にはlayout、道路の各segment長・全長・中央角度、面の内部anchorを持たせる。初回preflight内の走査で作り、パンでは再利用する。冷えた状態の候補構築は同期であり、追加のpoolやTaskは作らない。道路長の加算と線上位置の減算順序を維持し、repeat境界の丸めを変えない。文字の最終配置・全体衝突は毎回評価する。

候補の概算量も`MaxRetainedDrawingCpuBytes`へ計上し、構築予約と同時に予算を守る。候補配列が収まらなければ小さな費用見積りだけ保持し、従来の選択走査へ戻す。費用が記録上限を超える入力は大きな候補を作る前に拒否する。sourceの退役とstyle更新で対応する計上を解放する。CPU事前計算の共有ownerは`DrawingContentMemoryTracker2D`で追加・削除分だけ集計し、全保持内容の再走査を避ける。

2D側は行taskを再利用する2冪classのbucketへ直接詰め、完成したtask列を一度だけ追加する。frameデータと候補scratchの容量も再利用する。fillとstrokeの境界、resolve順、候補上限、非batch経路とatlasの再利用は維持する。小数パンの行範囲・配置と被覆計算は引き続き更新する。

静止時の全体再準備は、標準Buttonの子を含む描画内容が毎回新しい参照になることが原因だった。背景slotのない標準Buttonに既存の自身→子の保持経路を適用した。背景slotと派生Buttonは従来の独自順序を保つ。sceneの配置cacheは、空の親entryの内容参照が変わるだけでは無効化せず、実際の子の内容・変換・clip・順序を比較する。画像cacheや描画頻度の制限は追加しない。

MapsのCPU構築は`AllowDeferredGeometry = true`を選ぶ。原命令列とPathが予算に収まれば、派生解析だけが収まらないPathも保持し、足りない解析をhostの通常準備へ渡す。原入力自体が大きすぎる場合の直接記録、取消、精度と描画上限の検査は残る。汎用compilerの既定はfalseであり、従来の厳密な一括成功・失敗を維持する。

固定入力では、候補保持なしとのglyph配置一致、独立した矩形衝突の参照実装との一致、解析を遅延した曲線のGPU全画素一致、大きなPathのパン・style変更での共有、予算不足・退役・取消を検証した。UIの深い木を確認する既存テストで検出したviewport宣言探索のstack overflowも、反復走査へ修正した。

残る対象は、平行移動時の行task・実行計画の部分更新、共通描画へ渡す変換済みleafの生成、bindingとGPU命令記録の費用である。上表の改善案すべてを実装済みとするものではない。実測と制限は[GPU走査線の性能記録](../performance/drawing2d-gpu-scanline-retention.md)へ残す。

### 行実行計画の実験と道路配置の再利用

比較用の行ブロック保持は既定で無効とする。転送量は減ったがGPU処理が増え、frame時間の明確な改善を確認できなかった。比較設定を有効にすると、GPU走査線は可視範囲が64行以上の面について、形状と線形変換に依存する局所行を32行の固定ブロックに分ける。短い形状はブロック構築・保持の費用を避け、既存の行候補cacheを使う。各ブロックの候補数class、行taskのtemplate、候補数のprefixを保持する。パンでは可視な局所行範囲を検索し、各classの参照範囲・shape番号・整数移動量だけをframeへ渡す。新しく見えるブロックだけ追加し、倍率・回転が変われば別variantを使う。GPUはworkgroup内の一つのlaneで参照範囲からtaskを選び、共有してから既存の16 sample被覆処理へ進む。

この保持も既存のCPU・GPUデータ予算へ加算する。候補の保守的な和集合が2048辺を超える行、大きな局所座標、予算不足では従来の正確な行候補とtask組立てへ戻す。空行を含む被覆の初期化、atlas再利用、painter order、batchなしの経路を維持する。保持するものは候補と実行計画であり、描画済みの被覆ではない。

道路側は、既に全regionを保持し、途中に他のcommandがないstroke列について、参照配置を直接評価する。Path・線幅・cap/join・線形変換の一致を全件確認してから、変換・clip・色のbuffer領域だけ更新する。平行移動で変換済みcommand、正規化したstyle、型別DrawListを作り直さない。形状やstyleの変更、混在命令、非等方変換では従来の準備を使う。初回構築と一般の互換配送でのleaf複製は残る。

wgpu backendでは変更のないargument tableの登録snapshotと資源remapを再利用する。書込み・有効な登録のRelease・Disposeで無効化し、記録済みのsnapshotは変更しない。root引数、native bind groupと命令bufferのGPU寿命を共有する変更は含めない。複数frameの提出を重ねるring領域の導入も、この変更の範囲には含めない。
