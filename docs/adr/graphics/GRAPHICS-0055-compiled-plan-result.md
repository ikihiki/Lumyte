# ADR-GRAPHICS-0055: 両形式のコンパイル結果を共通のframe計画として定める

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`

## 背景

描画を組み立てる作者は、再利用するtemplateとframeごとの直接宣言から、何がコンパイル結果として得られるかを先に把握する必要がある。定義のBuild、frameのCompile、native準備、実送信を同じ「実行」と呼ぶと、再利用できる内容とGPU完了を区別できない。

基準コミットのsrc/Graphics/Lumyte.Graphics.RenderGraph/RenderGraph.csはCompileでCompiledRenderGraphを返し、CompiledRenderGraph.csはRecordを公開する。以下は、この基準実装に対して採用する共通結果の設計である。

## 決定

テンプレート形式と即時宣言形式は、同じframeのCompileAsyncからCompiledGraphicsPlanを生成する。これはframe所属の閉じた実行計画であり、再利用する定義、native command buffer、実行済み画像のいずれでもない。

### 結果の二つの水準

GraphicsのBuild結果とframeのCompile結果は、異なる水準の成果物である。

| 水準 | 成果物と所属 | 再利用の意味 |
| --- | --- | --- |
| 定義のBuild | GraphicsPipelineTemplate。不変の算法・factory・schema・能力・上限 | 新しいframeと入力をDeclareできる |
| frameのCompileAsync | CompiledGraphicsPlan。そのframeのinstance・version・producerと実行計画 | 別入力への再束縛や消費済frameの再実行はしない |

CPU専用CoreのIPipelineはこのGraphics結果の比較対象外であり、frameやGPU依存を強制しない。templateを再利用しても、in-flightの可変資源や入力内容を一つのcompiled結果へ差し替えない。

~~~text
直接Import / pass / effect ───────────────────────┐
定義 → Build → template → 同frameへのDeclare ────┤
                                                ↓
              frame.CompileAsync → CompiledGraphicsPlan
               → PrepareAsync（一回、最初のepoch）
               → session.CreateExecution → ExecuteAsync
               → 各epochのRecord / 明示Submit / 実完了 → 退役
~~~

### 閉じた結果に含まれる情報

CompiledGraphicsPlanは、有限manifest（実行対象の閉じた目録）と所属・所有条件を保持する。次表は概念上の内部情報であり、新しい公開フィールドの宣言ではない。

| 情報 | Compile成功時に固定すること | 後で確定できる値 |
| --- | --- | --- |
| 資源 | 論理ID・内容version・producer・read/write use・view/range・物理aliasの正規化 | 予約範囲内の実allocation/view |
| 評価とrecipe | deferred CPU node/edge、既知GPU kernel/recipe、Upload/Download slot | data-ready後のCPU結果・payload・転送内容 |
| 解析 | root、culling、要求ROIの合流、instance、一回Lower、依存順・barrier | 有界ExtentExprに従う実個数・dispatch量 |
| 配置とbinding | 生存期間、PhysicalBindingUse、table group・binding制約、有限予算 | epochのnative table・参照・PSO・payload patch |
| 区間と所有 | epoch依存・実完了待機境界、入力使用lease・retained ownerの台帳 | 各区間の実完了・command退役の証跡 |

- **固定する保証**: 全入口の構造とproducer依存を同じcompilerが検証する。未知のpass/kernel/edgeをfreeze後に追加せず、後段CPU評価も既知slotの値だけを埋める。
- **上限と実値**: schema/extent、最大node/pass/resource/binding数と保持bytesをcheckedで検証し、確保前に共通予算を予約する。評価時にもactual <= compiledの上限を検証し、超過で次epochをprepareしない。
- **まだ保証しないこと**: Compile成功だけでは全CPU/GPU結果がdata-ready、全native handleがmaterialize済み、command bufferが記録済み、画像公開済みとはならない。GPU完了や退役証明の代わりにもならない。
- **遅延評価**: 初期CPU評価と有界展開は実行・compile中に進められる。Download後のCPU評価は実GPU完了とmap/copy・必要退役後に再開するため、全CPU値のCompile前完了を要求しない。

### 利用者の変更前・変更後

同じ一回のぼかしについて、変更前はGraph固有のcompile結果を記録し、送信と完了待機を接続する。

~~~csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.ImageEffects;

EffectImage output = parent.AppendGaussianBlur(source, 3, 3);
parent.MarkOutput(output.Texture);
using var plan = parent.Compile();
using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
plan.Record(commands);
commands.Finish();
using IGraphicsSubmission submitted = device.Queue.Submit([commands]);
await submitted.WaitAsync();
// GPU完了後にcommand、planを返す。
~~~

変更後は、入力の組立て方にかかわらず同じCompiledGraphicsPlanを受け取る。次は直接宣言を入力にした提案APIの例であり、template.Declareで作った同frameの出力でもCompile以降は同じである。

session、device、入力viewと独立use lease、既知のincoming state/version、有限予算、GraphicsExecutionModuleの登録・開始は初期化済みとする。固定ownerのphase pumpを非同期待機中も続け、取得した全ownerを直ちにアプリの回収台帳へ登録する。

~~~csharp
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.RenderGraph;
using Lumyte.Graphics.ImageEffects;

var frame = session.CreateFrame();
var graph = frame.AsRenderGraph();
PlanImage input = graph.ImportImage(sourceView, sourceUseLease, description, incoming, contentVersion);
PlanImage output = graph.AppendEffect(new GaussianBlurEffect(3, 3), input);
graph.Export(output);
CompiledGraphicsPlan result = await frame.CompileAsync(ct);
PreparedGraphicsExecution prepared = await result.PrepareAsync(ct); // 一回だけ。
GraphicsExecution execution = session.CreateExecution(prepared); // 一回だけclaim。
await execution.ExecuteAsync(ct); // 全epochの実GPU完了と必要command退役。
await execution.RetireAsync();
await result.RetireAsync();
await frame.RetireAsync();
~~~

正常時の退役順を示す例である。失敗・取消しではownerを保持してdrain・回収へ進み、無条件Disposeで解放しない。手動経路はPresentを暗黙実行せず、表示は別途取得targetと共同送信の契約へ接続する。

### 検証と同じ実行経路への受渡し

結果は同sessionのidentity・予算・回収台帳を使い、別allocatorや第二のexecutorへ載せ替えない。

- **admission**: 入力のschema、有限extent、要求能力、device世代、frame、scope期限、内容version、producer、独立使用権を検証する。default/foreign/stale、能力不足、上限超過と循環依存を拒否し、全opaque子とbinding identityをCPU processor開始前・各宣言操作前にも照合する。
- **中間version**: 旧handleを最新内容へ更新しない。外部readerを含む旧内容は順序付け、別配置または明示copyで保存し、不可能なら失敗する。semantic useとwhole-tableの物理露出の保持区間を合わせ、dead producerを物理露出で復活させない。
- **一回権**: 手動CompileAsync、統合frame.ExecuteAsync、共同batch記録は同じatomic one-shot権で競合する。最初のawait前にclaimし、失敗・取消し後も同frameを再実行せず、freeze後の追加を拒否する。
- **準備と実行**: PrepareAsyncは一回だけ最初のepochと全体ownerを代表するpreparedを返す。CreateExecutionが一回claimし、後続epochの準備は唯一の実行内で行う。Recordは確保・登録・I/Oをせず、明示実行だけが送信する。

### 独立出力と失敗時の保持

次frameへ出力を残す場合は、手動経路でも準備前のexport予約と成功後の独立使用権を使う。

- **予約**: Export rootにした出力をCompile後・Prepare前にresult.ReserveImageExport(output)へ渡す。最終epochが未materializeでも論理producer/epoch/最大保持量を予約できる。prepared.AcquireImageExportは予約済ownerを取得するだけでValue公開やSubmitはしない。
- **公開**: 全最終producer成功・実GPU完了・必要command退役後だけValue/AcquireUseを許す。Export宣言やPlanValueだけでは画像使用leaseを取得できず、frame間の受渡しには既知state/version付き独立useを用いる。
- **保持**: export/useの最後の返却までallocation/view/registrationとretained予算をpinする。prepared ownerが残るCompiledGraphicsPlanの退役は拒否し、同じcommand-first台帳で再試行する。

sessionの同じ台帳が、両形式の資源identity、予算、部分準備、受理済み／受理不明の仕事を追跡する。templateを別executorとして動かして結果leaseだけを継ぎ足さず、全frameの依存解決を一つにする。

Declareや直接宣言の失敗で無効になったframeは部分実行しない。実行・待機取消しでも開始済み仕事とownerを保持し、GPU完了または信頼された退役証明に基づき回収する。例の正常終了だけを示すDisposeを、失敗時の強制解放へ転用しない。

Submit受理不明ではowner・予算を隔離し、既知submissionのDrainと信頼されたdevice世代退役証明による回収を区別する。証明なしの有限時間freeは保証せず、cleanup失敗を同台帳へ残し、主例外を隠さず成功済返却を繰り返さない。

### 境界ごとに確定する内容

| 境界 | 確定する内容 | まだ行わないこと |
| --- | --- | --- |
| Complete / Build | 算法、factory、不変capture、typed edge、schemaと要求上限 | frame固有の内容version・binding・送信を固定しない |
| frameへのDeclare／直接宣言 | instance、入力所属、producer依存、有限recipeと転送slot | GPU送信、実Host結果を待つ評価をしない |
| Compile | 全入口のroot・culling・依存順・配置／binding計画 | 未完了GPU結果をCPU値として読まない |
| epoch Prepare | 当該区間のnative資源・table・payload・PSO | 実送信を隠さず、未知recipeを追加しない |
| Record / Submit / 実完了 | 準備済command記録、明示送信、完了確認 | 記録・待機取消しだけを完了と扱わない |

この表は責務の境界であり、実Host評価の全てがCompile前に完了する指定ではない。GPU結果に依存するCPU評価はDownloadと実完了後に再開し、予約済みslotと事前上限の範囲だけで後段区間を進める。

### 契約と API 差分

固定基準コミットに対する提案宣言を示す。共通結果の公開型はここで一度だけ宣言し、Prepare/実行/画像ownerの型を再宣言しない。採用したメンバーと契約を維持し、公開APIを追加・削除・改名する整理ではない。

~~~diff
 namespace Lumyte.Graphics.Planning
 {
+    public sealed class CompiledGraphicsPlan : IDisposable
+    {
+        // Export済の最終PlanImageだけ。Prepare前に論理producer/epoch/最大保持量を予約。
+        public GraphicsImageExportReservation ReserveImageExport(PlanImage output);
+        // 一回だけ。最初の区間を準備し、全epochの実行/ownerを代表するpreparedを返す。
+        // 後段の区間準備は唯一のGraphicsExecutionが内部で進める。Submitなし。
+        public ValueTask<PreparedGraphicsExecution> PrepareAsync(CancellationToken cancellationToken);
+        // export/useを含むprepared ownerが残れば拒否し、回収台帳で再試行可能。
+        public ValueTask RetireAsync();
+    }

 }
~~~

## 検討した代替案

- 二形式ごとに別compile結果とexecutorを持つ: 各入口は独立できるが、資源version・binding・予算・完了台帳が分散するため選ばない。
- templateのBuild結果をframeのcompiled結果と同一視する: 一つの成果物に見えるが、入力所属・実行一回権と再利用する算法の寿命が衝突する。
- 全値と全native資源をCompile時に確定する: 単一区間では単純だが、実GPU結果に依存する後段CPU評価と有限slotによる複数epochを表せない。

## 結果と影響

利用者は先に共通結果の保証と未確定値を理解し、入力を直接宣言するかtemplateから展開するかを選べる。結果の同一性は実行契約の共通化であり、frame間の結果cacheやCompile省略、速度向上の保証ではない。

- **受入条件**: 両形式と混在frameが同じCompiledGraphicsPlanへ至り、root・依存・binding・寿命を一つに解決する。CompileだけでSubmit・Value公開しないこと、actual上限、foreign/stale/default、one-shot競合、受理不明隔離とcleanup再試行を確認する。
- **検証範囲**: 文書検査は構造と参照の検査であり、実装・native統合・GPU動作や性能の成立を認定しない。
