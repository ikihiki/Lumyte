# ADR-GRAPHICS-0078: 画面タイルとローカル座標の準備資産を独立させる

- 状態: 採用
- 日付: 2026-12-06
- 基準コミット: `ed7873b8dee95f92af45c5b5816eea6010c02d9f`

## 背景

[DrawList2D](https://github.com/ikihiki/Lumyte/blob/ed7873b8dee95f92af45c5b5816eea6010c02d9f/src/Graphics/Lumyte.Graphics.Drawing2D/Model/DrawList2D.cs)は描画内容を保持し、[Renderer2D.PrepareAsync](https://github.com/ikihiki/Lumyte/blob/ed7873b8dee95f92af45c5b5816eea6010c02d9f/src/Graphics/Lumyte.Graphics.Drawing2D/Execution/Renderer2D.cs)は描画先を受けて一回の実行を準備する。動的な描画では、画面を小領域へ分割することと、同じ内容を移動して使うことを同じcache単位にすると、視点変更が形状の準備まで無効化する。地図以外のUIや図面にも使えるよう、二つの座標系と寿命を分ける必要がある。

## 決定

画面タイルを出力pixelの実行単位とし、準備資産をコンテンツのローカル座標の保持単位とする。同じ資産を複数の配置instanceと画面タイルから参照し、transform変更では依存する実行planと品質別データだけを更新する。

### 利用者の変更前・変更後

従来は命令列と描画先を`PrepareAsync`へ渡し、その実行の準備結果を得る。変更後は同じ命令列に対して表示前の準備要求を登録でき、保持したscene内の配置とframe側のview変換を別々に変更できる。

次は事前準備の操作である。`renderer`と不変の`content`の生成・解放は呼び出し側で行う。

```csharp
using var request = renderer.RequestPreparation(content, new()
{
    MaximumPhysicalScale = 4,
    MaximumErrorPixels = .25f,
    PreferredLocalTileSize = 512,
});
await renderer.AdvancePreparationAsync(2, cancellationToken);
```

準備要求は登録時に完了を待たない。`AdvancePreparationAsync`は共有queueのCPU作業を協調的な時間予算で進め、GPUのuploadとsubmitは行わない。要求の解放で他の配置から参照する資産を無効化しない。

### 三つの座標と資産

| 区分 | 内容と識別 | 更新条件 |
| --- | --- | --- |
| ローカル準備資産 | 不変命令、形状、曲線解析、局所boundsと索引 | 内容・style・品質の依存変更 |
| 配置instance | content参照、nodeの世代、transform、clip、描画順 | 配置、clip、順序の変更 |
| 画面tile実行plan | 最終targetのtile座標と順序付き候補、被覆等 | view、DPI、target、依存する配置の変更 |

ローカルのコンテンツタイルは準備・検索用に分割できる。同じ命令を参照する複数tileを別々の透明描画へ変えず、画面tileで重複を除く。公開入力は一般の2D形状を維持し、利用者へ動的な三角形の作成を求めない。

### 画面分割の契約

画面tileは物理pixelの半開区間を所有する。元の命令順、root sample位置、paint座標、clip、NonZero／EvenOddを保ち、tile境界へ追加のAAを掛けない。tile内にedgeのない大きい面も、内部判定の情報を共有して描く。

次は画面分割を選ぶAPIである。`device`と描画rendererの所有権は既存契約を使う。

```csharp
using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault())
{
    Tiling = new() { TileSizePixels = 256 },
};
```

`Tiling = null`は分割しない。辺長を変えて描画の意味を変えない。未対応の描画区間は元の順序で通常描画へ戻し、省略しない。色画像の保存は独立した機能とし、静止時も描画要求に応じてベクター描画を実行する。

### transformによる再利用の契約

ローカル資産をviewportで切り落とさず、現在のtransformで可視領域を検索する。曲線近似はdevice変換後の誤差を検査し、品質profileを超えたら派生資産を追加準備する。小数pixel移動でも最終被覆の位相は更新する。

次はframe設定である。sceneへの配置、snapshotと描画先の生成、および戻り値のframeのRecord・submit・GPU完了確認・Retireは呼び出し側が行う。

```csharp
using var frame = await renderer.PrepareAsync(snapshot, target, new DrawingFrameOptions2D
{
    ViewTransform = cameraToView,
    Availability = DrawingFrameAvailability2D.Progressive,
    Fallback = DrawingFallbackPolicy2D.OmitUnready,
    PreparationBudgetMilliseconds = 2,
}, cancellationToken);
```

view変換だけを変える場合、contentを記録し直さず、全nodeのrevisionも書き換えない。準備済みの形状を使っても、倍率依存のstrokeや走査行、clip、被覆は再計算が必要な場合がある。

旧coverageを再投影する一時表示の許可は`ReprojectPrevious`で明示的に選ぶ。同じ内容revisionと互換性のある配置だけへ適用し、近似表示数をframeに記録する。Completeでは近似を使わず、現在の表示に必要な準備を終えてから返す。ローカル資産から現在のsampleを評価できる方式は、許可があっても正確な結果を描画できる。

### API差分

名前空間は`Lumyte.Graphics.Drawing2D`とする。主要な追加操作は次のとおりとする。

```csharp
// Renderer2D
public DrawingTilingOptions2D? Tiling { get; init; }
public DrawingPreparationOptions2D PreparationOptions { get; init; } = new();
public long SharedNumericPayloadHits { get; }
public long ReusedNumericUploadBytes { get; }
public DrawingPreparationTicket2D RequestPreparation(
    DrawList2D content, DrawingPreparationProfile2D profile);
public DrawingPreparationTicket2D RequestPreparation(
    PrecomputedDrawingContent2D content, DrawingPreparationProfile2D profile);
public ValueTask<DrawingPreparationProgress2D> AdvancePreparationAsync(
    double cpuBudgetMilliseconds, CancellationToken cancellationToken = default);
public ValueTask<PreparedDrawingFrame2D> PrepareAsync(
    DrawingSnapshot2D source, RenderTarget2D target,
    DrawingFrameOptions2D options, CancellationToken cancellationToken = default);

// DrawingPreparationTicket2D : IDisposable
public DrawingPreparationProgress2D Progress { get; }
public void Dispose();

// PreparedDrawingFrame2D
public DrawingPreparationProgress2D PreparationProgress { get; }
public DrawingTileStatistics2D TileStatistics { get; }
```

設定型は不変のrecordとし、値の契約を次のように定める。

| 型 | 主要propertyと既定値 |
| --- | --- |
| DrawingTilingOptions2D | TileSizePixels = 256、MaxPlanBytes = 16MiB、MaxScratchBytes = 32MiB |
| DrawingPreparationProfile2D | MaximumPhysicalScale = 4、MaximumErrorPixels = 0.25、PreferredLocalTileSize = null |
| DrawingPreparationOptions2D | MaxCpuBytes = 128MiB、MaxGpuBytes = 128MiB、MaxQueuedGroups = 4096 |
| DrawingFrameOptions2D | ViewTransform = Identity、Availability = Complete、Fallback = OmitUnready、PreparationBudgetMilliseconds = 2、MaximumUploadBytes = 4MiB |

`DrawingFrameAvailability2D`はComplete／Progressive、`DrawingFallbackPolicy2D`はOmitUnready／ReprojectPreviousを持つ。CompleteとReprojectPreviousの組合せは`ArgumentException`とする。既存のPrepare overloadはComplete相当の動作を維持する。

辺長・予算・品質値は正で有限とし、不正値は`ArgumentOutOfRangeException`とする。Progressiveのupload予算は0か256byte以上を許す。view行列は有限かつ可逆とし、不正値は`ArgumentException`とする。Completeは時間・upload予算で部分結果を返さず、Progressiveは予算内で準備できた部分からframeを構成する。

`DrawingPreparationProgress2D`はReady／Pending／Failedの単位数、CPU保持量、build数、残りcopy量、直前と最大のslice時間を表す。ticketのReadyはローカル解析が使用可能な状態とし、未提出のupload完了を意味しない。frameはそのframeで描画できる資産をReadyとして報告する。`DrawingTileStatistics2D`は完全・未完成tile、近似表示、参照数、plan／scratchの課金量、通常描画へ戻した区間数を示す。

### 公開、所有権、非同期処理

device別資産と準備queueはrendererが所有し、同じcontentの要求を共有する。公開のframeは一回限りの使用権とし、GPU完了とcommand memoryの解放前に使用資産を退役させない。外部画像やnative資源の寿命・同期の責務は維持し、descriptorの直接更新方針をこのcacheの都合で変更しない。

CPU・GPU・queueの予算に共有資産、進行中の一時領域、frame使用中の資産も課金する。planの上限はprepared pageごとに適用し、全planを全体CPU予算へも課金する。既存retentionと共有する所有物を一度ずつ数え、retained資産は保守的なallocation予算でも検査する。driver全体の厳密な物理メモリ上限とは区別する。予算不足ではProgressiveはPendingの理由を返し、Completeは必要量を含む`InvalidOperationException`で失敗する。暗黙のGPU待機や無制限の確保を追加しない。

同じrendererで準備操作を並行実行しない。jobは必要な不変値と資源参照を保持し、frameをまたいでsceneのread leaseを握らない。キャンセルは呼び出しを中止し、公開済み資産や別要求から参照される共有jobを破壊しない。

2Dがcacheへ保持する実行資産は、元命令とCPU解析、対応するGPU資源を一つの所有単位にする。表示リストからの除去では所有を返さず、予算による退避やrenderer世代の終了でまとめて解放する。呼び出し側が別に保持する入力や事前計算結果は共有参照とし、cacheの退避で外部の所有権を破壊しない。

部分公開中は元の命令の部分列を描くため、合成全体の完成は保証しない。隔離groupやfilterは必要な依存と一緒に公開し、範囲を求められない処理は全体実行へ戻す。レイヤー・filterとの接続はRenderGraph側のadapterが行い、通常Drawing2Dに依存を加えない。

## 検討した代替案

画面tileのkeyで形状まで保持すると、camera変更で再利用できる資産も失効する。ローカルtileだけで最終出力を分割すると、画面負荷の偏りやDPIによる大きさの変化を扱いにくい。描画済み画像のみを移動する方法は高速だが、解像度とAA、線幅の再評価を別に必要とするため、正確な形状再利用の代わりにしない。

## 結果と影響

準備した同じ内容を移動・複製でき、画面の実行単位を内容の分割から独立に選べる。索引、品質検査、命令順、共有資産とframeの寿命を管理する費用は増える。tile数が増える場合の参照増幅やGPU pass数も抑制する必要がある。

検証は画面分割の有無と資産再利用の有無の4構成で行う。画素、境界、塗り規則、stroke、clip、外部描画、filter、並行frameとdevice lossを検査する。CPUとGPUの時間、準備遅延、保持量を測り、設計だけで60fpsや高速化を保証しない。
