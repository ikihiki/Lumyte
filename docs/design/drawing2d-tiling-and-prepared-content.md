# 汎用2Dの画面タイルと準備済みコンテンツ

この文書は汎用2Dの公開契約と実装方針を定める。通常のRenderer2Dへ画面タイルと独立した準備queueを実装した。対象は地図、スクロールUI、図面、ベクター編集、グラフなどの動的な2D描画とする。

## 二つの独立した単位

画面の分割と、描画内容の準備・再利用を独立させる。一つの準備済みコンテンツが多数の画面タイルへ描画される場合と、一つの画面タイルへ多数のコンテンツが重なる場合の両方を扱う。

| 単位 | 座標系 | 識別と寿命 | 保持するもの |
| --- | --- | --- | --- |
| コンテンツの準備単位 | コンテンツのローカル座標 | 不変の命令列・ページ・品質profile。画面外でも保持可能 | 命令、形状、局所bounds、曲線解析、空間索引、再利用できるGPU payload |
| 配置instance | 親／scene座標 | scene nodeとその世代 | content参照、transform、clip、描画順 |
| 画面タイル | 最終描画先の物理pixel | 描画先の世代・tile座標・依存revision | 可視候補、順序付き実行span、clip参照、必要なscratchの範囲 |

```mermaid
flowchart LR
    C[不変の2D命令] --> P[ローカル座標で準備した資産]
    P --> I[配置instanceとtransform]
    I --> B[画面タイルへの振り分け]
    B --> R[順序を保ったGPU描画]
    V[カメラ・DPI・描画先] --> B
    V --> R
```

入力はpath、stroke、paint、画像、文字の描画内容のままとする。利用者に動的な三角形の生成を求めない。内部の三角形化、解析的被覆、走査線、compute等の選択は2D側が行う。

## 画面全体を分割して描く

### 座標と分割

画面タイルは最終targetの物理pixelを256×256で分割する。256は初期の比較用設定であり、128／256／512を測定して既定値を決める。末端のタイルはtargetの端までの大きさとする。

scene座標からroot pixelへの変換を`M`とし、タイルの原点を`O`とする。タイル内で計算する場合も、sample位置は`rootPixel = O + tileLocalPixel`で求める。AA、paint、clipの評価は同じroot sample位置を使い、タイルごとに原点を丸め直さない。

タイルの所有範囲は整数pixelの半開区間`[left, right) × [top, bottom)`とする。全出力pixelをちょうど一つのタイルが所有する。タイル境界は出力の所有制限であり、図形へ追加するAA付きpath clipにはしない。

### 振り分けと順序

コンテンツ内のbounds索引を配置transformで検索し、タイルごとの描画候補を作る。最初の実装では保守的なboundsと区間索引を使い、索引の種類は公開APIへ固定しない。stroke幅、cap、join、miter、AAの到達範囲をboundsへ含める。

各候補はsceneの描画順とcontent内の命令順を持つ。各タイルの命令列は元の命令列の部分列とし、交差する命令の順序を変えない。透明な図形が重なる場合も同じ順序で合成する。

大きい背景や全画面pathの参照を全タイルへ複製すると、索引と転送量が増える。多数のタイルに跨る命令は共通spanとして保持し、タイル固有の候補と描画順で併合する。内部の準備単位や索引を分割しても、同一の塗りを別々の透明描画へ分解しない。

### 穴、自己交差、stroke、clip

タイルへpathのboundsが入ることと、そのタイル内に境界edgeがあることは異なる。タイル内にedgeがなくても、大きな面の内部なら塗る必要がある。穴と自己交差は元のcontourとNonZero／EvenOddの規則を維持する。

走査線方式では、左境界での初期winding／parityと、行に寄与する交点を与える。タイルの中にあるedgeだけを集めてwindingをゼロから始めない。CPU被覆、解析方式等も、同等の内部判定を保証できる方法を使う。

strokeはローカル形状のまま検索・描画し、タイルの端で新しいcapやjoinを作らない。dashの位相は元のpathの距離から計算する。画面タイルへpathを切って、それぞれ独立したpathとしてstrokeする方法は使わない。

任意のpath clipと複数clipの積はroot座標で評価する。clip maskを分割する場合も同じsample格子と塗り規則を使う。画面タイルの所有境界と、利用者が指定したclipのAAを分離する。

### GPUの実行単位

画面タイルごとにRenderer、pipeline、descriptor heap、全画面coverageを作らない。device共有のpipelineとpage化したbufferを使い、instance、tile span、transform、clip参照をまとめて転送する。

通常のsource-over描画は同じattachmentの中でscissor／tile IDにより出力を分離する。タイル×命令ごとにrender passを増やす構成を標準にせず、方式が対応する範囲でcompute dispatchとinstance drawをまとめる。同じ出力pixelへ書く処理の合成順と同期は方式ごとに保証する。

外部rendererが保守的なboundsやタイル内実行を提供できない場合、その連続した描画区間を通常の全画面実行として挟む。前後のタイル区間との順序を維持する。未対応の命令を省略したり、誤ったboundsでcullしたりしない。

### レイヤーと非局所処理

通常の描画はDrawing2D内で完結させる。隔離レイヤー、blur、shadow、backdrop読み取り等はDrawing2D.RenderGraph側のadapterが依存範囲を宣言する。必要な入力範囲は出力タイルより広い場合がある。

有限半径のfilterには余白を持つ入力領域を与え、最終的に所有pixelだけを合成する。半径を保守的に求められない処理はlayer全体を評価する。group opacityはgroupを一度合成してから適用し、タイル内の子へそれぞれ乗算しない。

### 静止時と変更時

静止時は可視候補、実行span、資産とbindingを再利用する。描画要求がある各frameではベクター描画を実行する。画面タイルを導入するだけで、描画済み色画像が保持されるとは扱わない。

transform変更では配置索引と関係するタイルの実行planを更新する。内容変更では旧boundsと新boundsの両方、順序変更では影響する重なり区間、clip変更では依存する子を無効化する。camera変更では画面全域のタイルplanが変わり得るが、ローカル資産の準備は共有できる。

「変更していないタイルを描かない」には、色画像を保持するか、保持済みtargetを使う別の契約が必要となる。swapchain、clearされるtarget、外部から変更されるtargetで、前frameのpixelが残るとは仮定しない。色画像cacheはこの設計の必須要件へ含めない。

## 事前準備してtransformで移動する

### 資産を三段階に分ける

| 段階 | データ | 主な依存 | 再利用 |
| --- | --- | --- | --- |
| A: 基本資産 | 不変命令、contour、曲線係数、局所bounds、弧長・stroke解析、局所索引 | content、style、元のpath、準備profile | 配置とviewportを変えて共有する |
| B: 品質別資産 | 許容誤差内の曲線近似、strokeの派生形状、device用payload | A、変換の特性、描画方式、品質 | 条件が合うinstance間で共有する |
| C: frame実行plan | screen tileの候補、clip、走査行・被覆、instance情報、target binding | A／B、現在のtransform・target・sample格子 | 依存条件が変わらない範囲で保持する |

AとBはviewportの外にある形状も保持する。準備時の画面へclipしたcoverageを、完全なコンテンツの代わりに保存しない。巨大なcontentは不変の命令ページと局所領域へ内部で分け、必要範囲から準備する。巨大pathのwinding等の大域情報は分割後も共有する。

コンテンツの準備単位は画面の格子から独立に識別する。標準実装は不変のcontentとprofileをkeyにし、命令ページとpathのローカル区間索引を保持する。利用者が局所領域ごとにDrawListとscene nodeを作る場合も、この仕組みをそのまま使える。`PreferredLocalTileSize`は最適化のヒントであり、標準実装は格子幅を強制せず既存の局所索引を選ぶ。

コンテンツタイルは準備と検索の単位であり、別々にalpha合成する単位ではない。複数tileで参照する同一命令・primitiveはIDを共有し、画面tileの実行planで重複を除く。同じpathを内部で分割する場合は、edge等の部分データと元の命令IDを保存し、塗りとstrokeの意味を元の一命令として評価する。

同じcontentを複数箇所へ置く場合、A／適合するBを共有し、配置instanceだけを追加する。位置が変わるたびに命令列を再生して全頂点へtransformを焼き込む処理を通常経路にしない。GPUに渡す配置用bufferは形状bufferから分ける。

scene全体のcamera変換はframe側の`ViewTransform`へ渡す。nodeごとの配置変更とは区別し、camera変更だけで全nodeのproperty revisionを書き換えない。sceneの索引をviewの逆変換で検索し、可視候補の範囲で画面tileへ振り分ける。固定UIと移動する図面を混在させる場合は、別のscene／描画区間として合成できる。

### transformごとの扱い

| 変更 | A／B | Cと最終被覆 |
| --- | --- | --- |
| 整数pixel平行移動 | 原則再利用 | 候補領域・clip・配置を更新。格子条件が一致する行情報等は任意に再利用 |
| 小数pixel平行移動 | 再利用 | AAのsample位相が変わるため、最終被覆は現在の格子で評価する |
| 一様拡縮 | Aを再利用。品質範囲内のBを再利用 | strokeのmetric、線幅、被覆とタイルplanを更新 |
| 回転・非一様拡縮・せん断 | Aを再利用。Bの成立条件を検査 | conservative bounds、索引検索、clip、stroke、走査行等を更新 |
| DPI変更 | Aを再利用。必要ならBを追加 | physical scale、target、sample格子、clipを更新 |
| 内容・paint・stroke変更 | 変更した依存だけを無効化 | 使用する資産・planを差し替える |

曲線近似の誤差は物理pixelで検査する。ローカル誤差を`e`、ローカルからdeviceへの線形変換を`L`とすると、保守的に`最大特異値(L) × e <= 許容pixel誤差`を成立条件にする。成立しなければBを作り直すか解析方式を使う。倍率のbucketだけで誤差を保証したことにしない。

準備profileの最大倍率は事前準備の目安であり、描画可能な倍率を制限する値ではない。現在の変換がprofileを超えた場合も誤差を検査し、Completeでは必要な品質を追加準備する。Progressiveでは明示されたfallback方針に従う。

strokeは`StrokeMetricSpace2D`の意味を保つ。線幅をpathと一緒に拡縮する場合と、content配置後の親座標で決める場合を同じ派生形状で扱わない。丸いcapが非一様変換でどうなるかもmetricに従う。

paintも評価座標を保持する。図形に固定されたgradient／patternは図形と移動し、親側の評価座標を持つものはその座標へ写す。画像の内容世代、sampler、clip、外部資源の変更を依存keyへ含める。文字はlayoutとglyph形状を再利用し、pixel snapping等のdevice依存処理はCで評価する。

### 正確な再利用と一時表示

通常モードは、現在のtransformとsample格子で正しい描画になる資産だけを使う。小数移動やズームで、旧coverageを引き伸ばしただけの画像を正確な結果とは呼ばない。Bの準備が不要でもCの再評価は必要になり得る。

逐次モードで呼び出し側が明示した場合だけ、最後の準備結果を再投影して一時表示できる。対象は同じ内容revision・同じ配置nodeのtransform変更とし、clip、合成方式、外部資源に互換性がない場合は使わない。内容差し替え後の古いpaintや文字の表示は、このfallbackへ暗黙に含めない。

一時表示は許容品質を満たす結果と区別し、frame統計へ残す。旧coverageの外に新しく入る領域は、元のA／Bから準備して描く。Mapの親タイル、LOD、データ取得はMapが決め、汎用2Dが推測しない。

## フレームをまたぐ準備と公開

作業queueは画面タイル単位の重複した準備を持たず、共有するA／Bの準備jobを一つ持つ。可視領域の欠落を埋めるjobを優先し、次に品質更新、最後に画面外の事前準備を進める。待ち時間による優先度の引上げを行い、大きいjobの飢餓を防ぐ。

画面tileの完成とcontentの完成は別に集計する。準備単位が完成しても、同じpixelへ重なる別の命令が未完成なら、画面tileの結果は完全ではない。タイル内のfilterや隔離groupは依存する入力と一緒に公開する。

逐次表示は「表示した命令の順序」を保つが、未完成の命令がある間の画面は完全な合成結果ではない。厳密な画面が必要ならCompleteモードを選ぶ。ラベル衝突判定やUI layoutはホスト側で完了させたsnapshotを渡し、画面tile内で独立にlayoutし直さない。

準備は大きいpathの内部、命令ページ、索引block、転送chunkにも中断点を持つ。時間予算は協調的な目標であり、JIT、GC、driver処理まで含む上限は保証しない。巨大path一つを分割できずに予算超過した場合は計数し、小さいtile設定だけで解決したことにしない。

## API案

次は実装したAPIの主要部分である。既存の`DrawList2D`、`DrawingScene2D`、`DrawingSnapshot2D`、一回限りの`PreparedDrawingFrame2D`を使い、もう一つのsceneを作らない。既存の`Renderer2D.PrepareAsync` overloadはCompleteの動作を維持する。

```csharp
// namespace Lumyte.Graphics.Drawing2D
public sealed record DrawingTilingOptions2D
{
    public int TileSizePixels { get; init; } = 256;
    // prepared pageごとのplan上限。CPU全体の上限にも課金する。
    public long MaxPlanBytes { get; init; } = 16 * 1024 * 1024;
    public long MaxScratchBytes { get; init; } = 32 * 1024 * 1024;
}

public sealed record DrawingPreparationProfile2D
{
    public float MaximumPhysicalScale { get; init; } = 4;
    public float MaximumErrorPixels { get; init; } = .25f;
    public float? PreferredLocalTileSize { get; init; }
}

public sealed record DrawingPreparationOptions2D
{
    public long MaxCpuBytes { get; init; } = 128 * 1024 * 1024;
    public long MaxGpuBytes { get; init; } = 128 * 1024 * 1024;
    public int MaxQueuedGroups { get; init; } = 4096;
}

public enum DrawingFrameAvailability2D { Complete, Progressive }
public enum DrawingFallbackPolicy2D { OmitUnready, ReprojectPrevious }

public sealed record DrawingFrameOptions2D
{
    public Matrix3x2 ViewTransform { get; init; } = Matrix3x2.Identity;
    public DrawingFrameAvailability2D Availability { get; init; }
    public DrawingFallbackPolicy2D Fallback { get; init; }
    public double PreparationBudgetMilliseconds { get; init; } = 2;
    public long MaximumUploadBytes { get; init; } = 4 * 1024 * 1024;
}

// Renderer2Dへの追加。Tilingがnullなら画面分割しない。
public DrawingTilingOptions2D? Tiling { get; init; }
public DrawingPreparationOptions2D PreparationOptions { get; init; } = new();
public DrawingPreparationTicket2D RequestPreparation(
    DrawList2D content, DrawingPreparationProfile2D profile);
public DrawingPreparationTicket2D RequestPreparation(
    PrecomputedDrawingContent2D content, DrawingPreparationProfile2D profile);
public ValueTask<PreparedDrawingFrame2D> PrepareAsync(
    DrawingSnapshot2D source, RenderTarget2D target,
    DrawingFrameOptions2D options, CancellationToken cancellationToken = default);

public sealed class DrawingPreparationTicket2D : IDisposable
{
    public DrawingPreparationProgress2D Progress { get; }
    public void Dispose();
}

// PreparedDrawingFrame2Dへの追加。
public DrawingPreparationProgress2D PreparationProgress { get; }
public DrawingTileStatistics2D TileStatistics { get; }
```

`RequestPreparation`は処理を完了させてから返す操作ではなく、viewportに依存しない準備要求を登録する。同じcontentとprofileの要求はrenderer内で共有する。外部の事前解析がある場合は、`PrecomputedDrawingContent2D`を受けるoverloadで既存の解析を利用し、CPU解析を重複させない。

この案のqueueは`PrepareAsync`が与える予算で進む。frameを作らない間のwarmupが必要なら、同じqueueを進める次の操作を使う。GPU uploadやsubmitは実行せず、CPU解析とpacked payloadの準備までとする。

```csharp
public ValueTask<DrawingPreparationProgress2D> AdvancePreparationAsync(
    double cpuBudgetMilliseconds, CancellationToken cancellationToken = default);
```

`DrawingPreparationProgress2D`はReady／Pending／Failedの単位数、CPU保持量、累積build数、残りのcopy bytes、最後のslice時間と最大slice時間、失敗・待機理由を返す。ticketのReadyはローカル解析が使える状態で、GPU uploadの完了を含めない。frameでは転送をそのframe内で完了できる単位をReadyとする。`PendingUploadBytes`は準備時点でGPU完了が未確認のcopy量であり、そのframe内に予定したcopyも含む。device内copyも保守的に転送予算へ課金する。

frameの`PreparationProgress`はそのframeが要求した単位の状態を値として保存する。`TileStatistics`は総tile数、完全なtile数、未完成tile数、近似表示数、参照数、plan／scratchの課金量、通常経路へ戻した区間数を返す。Readyな基本資産の数と、完全な画面tileの数を混同しない。

Progressiveでは、`PrepareAsync`が可視範囲の要求を更新し、CPU予算とupload予算で進めた後、その時点で描けるframeを返す。uploadはそのframeの命令へ記録し、消費側の描画より先に可視化する。大きいuploadはchunkへ分け、予算より大きい単位が永久に進まない状態を避ける。

Completeでは描画に必要な準備とuploadの完了を優先し、二つの予算で途中結果を返さない。CompleteとReprojectPreviousの組合せは`ArgumentException`とする。Progressiveの既定fallbackはOmitUnreadyで、近似表示は明示的に選ぶ。

### 使用例

以下の例は実装済みAPIを使う。device、target、contentの生成と、command bufferの入口・出口barrierはホスト側で行う。CPU準備と、繰り返し使うscene、frameごとの使用権を分ける。

```csharp
using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault())
{
    Tiling = new() { TileSizePixels = 256 },
};
using var scene = new DrawingScene2D();
DrawingNodeId2D node = scene.Insert(scene.Root, 0, content);
using var warmup = renderer.RequestPreparation(content, new());
await renderer.AdvancePreparationAsync(2, cancellationToken);

// カメラ操作ごとに配置を更新する。content自体は再記録しない。
scene.SetTransform(node, contentToView);
using var snapshot = scene.CaptureSnapshot();
using var frame = await renderer.PrepareAsync(snapshot, target, new DrawingFrameOptions2D
{
    Availability = DrawingFrameAvailability2D.Progressive,
    Fallback = DrawingFallbackPolicy2D.OmitUnready,
    ViewTransform = cameraToView,
}, cancellationToken);

using var commands = device.CreateCommandBuffer(new());
frame.Record(commands);
commands.Finish();
using var submission = device.Queue.Submit([commands]);
frame.AttachSubmission(submission);
await submission.WaitAsync();
commands.Dispose();
frame.Retire();
```

`AdvancePreparationAsync`の2msと`PrepareAsync`の2msは別の作業予算である。同じframeで両方を呼ぶ必要はない。通常の描画loopは後者だけでqueueを進め、前者は表示前や画面外の準備へ使う。

### 契約と所有権

rendererがdevice別の資産とqueueを所有する。ticketは準備要求の参照であり、frameやGPU command bufferではない。ticketの解放で他のinstanceの資産を無効化せず、最後の要求がなくなった未着手jobだけを取り消せる。ticketで固定する資産も上限へ課金し、上限を超える要求はPendingの理由として報告する。

`PreparationOptions`でCPU全体、GPU全体、待機単位数を制限する。`MaxPlanBytes`はprepared pageごとの上限で、全planをCPU上限へも課金する。標準record実装は追加のGPU tile scratchを使わず、`ScratchBytes`は0となる。共有pageは一度だけ課金し、進行中の一時配列、upload用staging、in-flight frameが固定する資産も計上する。既存retentionの資産と新cacheを同じ台帳で課金し、別々の上限による二重の保持枠を作らない。呼び出し側のtargetや外部画像は別に報告する。

予算不足ではidle資産を退役させ、進行中の資産を上書きして空きを作らない。Progressiveでは予算不足の理由を付けてPendingとし、そのframeを完成画像とは報告しない。Completeでは必要な使用権を収められなければ必要量を含む`InvalidOperationException`で失敗する。保持量は保守的な課金・admission値であり、driver内部や一時的なnative確保を含むVRAMの厳密な物理上限ではない。無制限の確保や、公開済み資産の解放を待つ暗黙のGPU待機で解決しない。これは資産の寿命管理であり、ArgumentTable更新時の同期検査やdescriptorの世代退避を追加する契約ではない。

一つのrendererで`AdvancePreparationAsync`と`PrepareAsync`を並行実行しない。解析をworkerへ逃がす場合も、device資源の作成と命令記録はbackendの契約に沿って直列化する。snapshotの値と必要な外部資源参照を内部jobへ保持し、呼び出し終了後までsceneのread leaseを握らない。外部textureの更新・寿命の責務は既存契約を維持する。

frameは資産の使用権を取り、GPU完了とcommand memoryの解放を確認してから返す。device lossでGPU資産と実行planを失効させ、元のCPU contentから再要求できるようにする。descriptorはArgumentTableの既存slotを直接更新する方針を維持する。この機構を理由にdescriptorのcopy-on-writeや暗黙の待機を追加しない。

tile辺長は正の整数、各byte予算は正数、時間・scale・誤差は正で有限でなければ`ArgumentOutOfRangeException`とする。Progressiveのupload予算は0か256byte以上を許す。0ではCPU準備と常駐済み資産の描画を進め、未初期化の資産を描かない。準備APIのキャンセルは呼び出しを中止し、既に公開済みの資産を破壊しない。共有jobは他の要求があれば継続できる。

`ViewTransform`はscene座標から論理描画先への有限で可逆な行列とし、不正値は`ArgumentException`とする。DPIとpixel originはその後に合成する。nodeの変換が退化した場合は既存の描画・clip契約を守り、viewの逆変換が使えることと混同しない。

`PreferredLocalTileSize`を指定する場合は、contentのローカル座標で正かつ有限とする。この値と画面tileのpixel辺長を一致させる必要はなく、値を変えて描画結果が変わってはならない。grid座標の表現上限を超えるcontentでは、領域をpageへ分けるか通常の索引へ戻し、座標を飽和させて形状を取り落とさない。

準備中の失敗はticketとframe統計で明示する。未対応の命令を通常経路で正しく描ける場合はfallbackし、どちらでも描けない場合はCompleteで例外、Progressiveでその単位をFailedとする。再試行は内容・profile・device世代の変更か、明示的な要求の作り直しで行い、毎frame同じ失敗を繰り返さない。

## 既存実験からの移行

現在の`ProgressiveFillRenderer2D`は論理単位ごとに`FillMethodRenderer2D`を保持し、画面内の走査線・coverage座標へ依存する。これを汎用資産としてそのまま公開せず、A／B／Cへ分離する。公開契約は標準のrecord rendererで実装する。GPU走査線等の方式固有の資産は、同じ座標・公開・寿命の契約に沿って分離する。Map用の実験rendererを汎用APIとして公開しない。

`SetPreparationGroup`等のヒントは既存の命令入力を使うadapterとして扱う。新しい保持型利用ではscene node、content revision、共有contentの参照から同じ情報を取り出す。画面tileをMapのtile IDへ結び付けず、Map側はデータ取得、LOD、スタイルpass、ラベルlayoutに専念する。

## 検証と測定

一括実行を参照にし、同一sample格子でtile辺長128／256／512と端数targetを比較する。穴、自己交差、タイル全面を覆う大きい面、半透明の重なり、境界を跨ぐstroke、dash、任意clip、gradient、pattern、glyphを含める。回転・反転・小数移動・非一様拡縮・DPI変更でも、見える命令やclipが欠落しないことを調べる。

保持targetと毎frame clearするtarget、全画面fallbackを挟む外部描画、blur等の余白、frame間で変更される外部画像も検査する。逐次公開では部分結果と完全結果を区別し、完成後の画素を参照と比較する。ticket解放、共有jobの取消し、古いnode世代、予算枯渇、device lossの寿命を検証する。

測定は「画面分割なし／あり」×「ローカル資産再利用なし／あり」の4構成を同じ入力で比べる。静止、平行移動、小数移動、拡縮、回転、部分更新、大きい単一pathを含める。CPU解析、単位照合、索引更新、tile振り分け、upload、GPU記録、GPU timestamp、全frame時間を分離する。

平均・p95・最大、60fps予算超過数、最初の可視contentまでの時間、正確な全表示への収束時間、近似表示数、常駐量、tile参照増幅率、pass／draw／dispatch数を報告する。事前準備時間と保持メモリを測定から消さない。Map以外のUIや図面でも比較し、画面分割だけで高速化するとは前提にしない。

## 標準record実装の動作

画面tileのspanはprepared page内で描画順に保持する。多数tileに跨る命令は共通spanへまとめる。同じpageのrender passを保ち、scissorと描画rangeを切り替える。planの予算に収まらないpageや外部rendererは通常経路へ戻し、描画を欠落させない。

transformに依存しないCPU解析はcontentとprofileで共有する。実際の物理倍率がprofileを超えた場合は、必要な精度のvariantを要求する。既存のPrecomputedDrawingContent2Dも直接取り込める。明示的な事前準備があるstrokeの派生形状は、平行移動に依存せず共有し、解析の精度をkeyへ含める。CPU解析に関する時間予算は協調的な目標で、現在は命令とpath間で中断する。大きい単一pathとframe固有のmetadata生成は予算を超える場合がある。

GPU側は完了確認済みの数値payloadをbit単位で照合して共有する。全体が一致しない場合も、先頭の形状データが一致すればGPU内copyへ置き換え、変更した後半だけをCPUからuploadする。形状と画面依存の候補索引が同じbufferに入る場合も、この方法で一部を再利用する。共有元はcopy完了まで保持し、未初期化のbufferを共有元にしない。

ReprojectPreviousは近似表示の許可であり、画像保存の要求ではない。標準record実装はローカル資産を使って現在のsample位置を評価するため、近似した旧coverageを引き伸ばさず、ApproximateGroupsは0となる。RenderGraphのlayer／filterは既存の別経路を利用し、この新しいPrepare overloadへ直接渡さない。

GPU転送はelement単位のchunkへ分割し、frameのRetireで進捗を確定する。AbortUnsubmittedではそのframeの進捗を戻す。完了するまで描画しない資産もcacheが所有し、frame slotや資源を失わない。共通の初期資源、shader作成、driver内部の転送はMaximumUploadBytesの対象に含めない。

SharedNumericPayloadHitsとReusedNumericUploadBytesは、再利用を選択した回数と、共有またはdevice内copyへ置き換えた予定upload量を示す。GPU timestampでも実行済みbyte数でもない。全frame時間や60fpsの成立は別に計測する。
