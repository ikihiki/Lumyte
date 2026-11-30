# ADR-GRAPHICS-0060: Graphics両形式のコンパイル結果をframe計画として特殊化する

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`

## 背景

描画を組み立てる作者は、再利用するtemplateとframeごとの直接宣言から、何がコンパイル結果として得られるかを先に把握する必要がある。定義のBuild、frameのCompile、native準備、実送信を同じ「実行」と呼ぶと、再利用できる内容とGPU完了を区別できない。

基準コミットのsrc/Graphics/Lumyte.Graphics.RenderGraph/RenderGraph.csはCompileでCompiledRenderGraphを返し、CompiledRenderGraph.csはRecordを公開する。以下は、この基準実装に対して採用する共通結果の設計である。

## 決定

テンプレート形式と即時宣言形式は、同じframeのCompileAsyncからCompiledPipelinePlanを生成する。これはframe所属の閉じた実行計画であり、再利用する定義、native command buffer、実行済み画像のいずれでもない。

### 結果の二つの水準

passiveな再利用定義とbuilderのCompile結果は、異なる水準の成果物である。

| 水準 | 成果物と所属 | 再利用の意味 |
| --- | --- | --- |
| CPU builderのCompile | CompiledPipelinePlan。型付きDAG・factory・要求上限と実行方法 | Reusable。毎回の新入力で一般評価する |
| TemplateBuilder.Build | PipelineTemplate。不変の算法・factory・schema・能力・上限 | 新しいGPU builderへDeclare/Invokeする |
| GPU builderのCompileAsync | CompiledPipelinePlan。そのframeのinstance・version・producerと実行計画 | 別入力への再束縛や消費済frameの再実行はしない |

Coreの共通結果CompiledPipelinePlanはDAGと実行方法の両方を所有する。CPU compilerとGraphics compilerはそれぞれinternal派生を返し、GPU builderのtyped/Unit Compileも同じ公開基底へ収束する。Declareは保存された定義metadataを同frameへ展開するauthoring操作であり、独立CPU実行結果を別の公開executorへ変換しない。一般CPU評価にframeやGPU依存を強制しない。templateを再利用しても、in-flightの可変資源や入力内容を一つのcompiled結果へ差し替えない。

~~~text
直接Import / pass / effect ───────────────────────┐
TemplateBuilder.Build → 事前解析済PipelineTemplate → 同frameへのDeclare ────┤
                                                ↓
              frame.CompileAsync → CompiledPipelinePlan
               → plan.PrepareAsync（束縛・予約のみ）
               → plan.ExecuteAsync(prepared)
               → 各epochのRecord / 明示Submit / 実完了 → 退役
~~~

### 閉じた結果に含まれる情報

CompiledPipelinePlanは、有限manifest（実行対象の閉じた目録）と所属・所有条件を保持する。次表は概念上の内部情報であり、新しい公開フィールドの宣言ではない。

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
- **遅延評価**: 初期CPU評価はExecuteだけで進める。構造と有限recipeはCompileで閉じ、実値は既知slotへ埋める。Download後のCPU評価は実GPU完了とmap/copy・必要退役後に再開するため、全CPU値のCompile前完了を要求しない。

### 利用者の変更前・変更後

変更前は基準コミットのRenderGraph.Compile/RecordでGraph固有の結果を受け取る。

~~~csharp
// 変更前: 同じ仕事の宣言と使用権は構築済み。
using var plan = graph.Compile();
plan.Record(commands);
// Finish・明示Submit・実完了確認後にcommand、planを返す。
~~~

変更後は入力の構築形式を問わず同じframeの結果を受け取る。frameは取得済みで、有限入力・独立使用権と全仕事を共通builderへ宣言し、最終出力をframe.Plan.Exportでroot化済みとする。

~~~csharp
using Lumyte.Graphics.Planning;

var result = await frame.CompileAsync(ct);
using var prepared = await result.PrepareAsync(ct);
using var executed = await result.ExecuteAsync(prepared, ct);

executed.Dispose(); // 結果scopeのpinを先に返す。
prepared.Dispose();
await result.RetireAsync();
frame.Dispose(); // Compile成功後は非所有。回収はplanが担当。
~~~

全ownerを取得直後に回収台帳へ登録する。正常時の退役だけを示し、失敗・取消しでは開始済み仕事のdrain・実GPU完了・必要command退役まで入力使用権とownerを保持する。固定ownerのphase pumpは待機中も継続する。

### 検証と同じ実行経路への受渡し

結果は同sessionのidentity・予算・回収台帳を使い、別allocatorや第二のexecutorへ載せ替えない。

- **admission**: 入力のschema、有限extent、要求能力、device世代、frame、scope期限、内容version、producer、独立使用権を検証する。default/foreign/stale、能力不足、上限超過と循環依存を拒否し、全opaque子とbinding identityをCPU processor開始前・各宣言操作前にも照合する。
- **中間version**: 旧handleを最新内容へ更新しない。外部readerを含む旧内容は順序付け、別配置または明示copyで保存し、不可能なら失敗する。semantic useとwhole-tableの物理露出の保持区間を合わせ、dead producerを物理露出で復活させない。
- **一回権**: 個別CompileとbatchのCompile/Sealは同じbuilder compile一回権で競合し、最初のawait前にclaim/freezeする。成功後はSingleUse planのPrepare admissionとrun.Executeの独立した一回claimへ進む。失敗・取消し後のbuilder再Compile、freeze後追加とrun再送信を拒否する。
- **準備と実行**: PrepareAsyncは一回だけ値非依存の既知準備と全体ownerを代表するpreparedを返す。plan.ExecuteAsyncが一回claimし、後続epochの準備は唯一の実行内で行う。Recordは確保・登録・I/Oをせず、明示実行だけが送信する。

### 独立出力と失敗時の保持

次frameへ出力を残す場合は、手動経路でも準備前のexport予約と成功後の独立使用権を使う。

- **予約**: Export rootにした出力をCompile前にframe.ReserveImageExport(output)へ渡す。最終epochが未materializeでも論理producer/epoch/最大保持量を予約できる。予約ownerは未materialize出力を保持し、Prepare成功でもValue公開やSubmitはしない。
- **公開**: 全最終producer成功・実GPU完了・必要command退役後だけValue/AcquireUseを許す。Export宣言やPlanValueだけでは画像使用leaseを取得できず、frame間の受渡しには既知state/version付き独立useを用いる。
- **保持**: export/useの最後の返却までallocation/view/registrationとretained予算をpinする。prepared ownerが残るCompiledPipelinePlanの退役は拒否し、同じcommand-first台帳で再試行する。

sessionの同じ台帳が、両形式の資源identity、予算、部分準備、受理済み／受理不明の仕事を追跡する。templateを別executorとして動かして結果leaseだけを継ぎ足さず、全frameの依存解決を一つにする。

Declareや直接宣言の失敗で無効になったframeは部分実行しない。実行・待機取消しでも開始済み仕事とownerを保持し、GPU完了または信頼された退役証明に基づき回収する。例の正常終了だけを示すDisposeを、失敗時の強制解放へ転用しない。

Submit受理不明ではowner・予算を隔離し、既知submissionのDrainと信頼されたdevice世代退役証明による回収を区別する。証明なしの有限時間freeは保証せず、cleanup失敗を同台帳へ残し、主例外を隠さず成功済返却を繰り返さない。

### 境界ごとに確定する内容

| 境界 | 確定する内容 | まだ行わないこと |
| --- | --- | --- |
| TemplateBuilder.Build | 算法、factory、不変capture、typed edge、schemaと要求上限 | frame固有の内容version・binding・送信を固定しない |
| frameへのDeclare／直接宣言 | instance、入力所属、producer依存、有限recipeと転送slot | GPU送信、実Host結果を待つ評価をしない |
| Compile | 全入口のroot・culling・依存順・配置／binding計画 | 未完了GPU結果をCPU値として読まない |
| epoch Prepare | 当該区間のnative資源・table・payload・PSO | 実送信を隠さず、未知recipeを追加しない |
| Record / Submit / 実完了 | 準備済command記録、明示送信、完了確認 | 記録・待機取消しだけを完了と扱わない |

この表は責務の境界であり、実Host評価の全てがCompile前に完了する指定ではない。GPU結果に依存するCPU評価はDownloadと実完了後に再開し、予約済みslotと事前上限の範囲だけで後段区間を進める。

### 契約と API 差分

基準実装にはない公開実行契約を追加する。従来の未統合案とは、共通abstract基底への継承とPrepare/Executeの意味を変更する。共通Graphics境界の正規宣言を重複せず、この判断は成果物と動作の契約を定める。

## 検討した代替案

- 二形式ごとに別compile結果とexecutorを持つ: 各入口は独立できるが、資源version・binding・予算・完了台帳が分散するため選ばない。
- templateのBuild結果をframeのcompiled結果と同一視する: 一つの成果物に見えるが、入力所属・実行一回権と再利用する算法の寿命が衝突する。
- 全値と全native資源をCompile時に確定する: 単一区間では単純だが、実GPU結果に依存する後段CPU評価と有限slotによる複数epochを表せない。

## 結果と影響

利用者は先に共通結果の保証と未確定値を理解し、入力を直接宣言するかtemplateから展開するかを選べる。結果の同一性は実行契約の共通化であり、frame間の結果cacheやCompile省略、速度向上の保証ではない。

- **受入条件**: 両形式と混在frameが同じCompiledPipelinePlanへ至り、root・依存・binding・寿命を一つに解決する。CompileだけでSubmit・Value公開しないこと、actual上限、foreign/stale/default、one-shot競合、受理不明隔離とcleanup再試行を確認する。
- **検証範囲**: 文書検査は構造と参照の検査であり、実装・native統合・GPU動作や性能の成立を認定しない。
