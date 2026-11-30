# ADR-GRAPHICS-0065: frameの一回実行と複数区間・独立出力の寿命を管理する

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`
- 変更関係: 一部変更
- 変更元: [GRAPHICS-0015](GRAPHICS-0015-render-graph.md#決定)の実用版の所有権とculling。
- 変更対象: 独自compile・一時資源・記録ownerを共通sessionへ移す。
- 継続する判断: 宣言依存・barrier・生存判定、GPU完了まで保持、明示送信。

## 背景

描画要求の作者は、CPUとGPUを往復する依存と、完了後も残す画像の所有権を一つの実行として管理する必要がある。基準コミットのsrc/Graphics/Lumyte.Graphics.RenderGraph/RenderGraph.csのCompileだけでは、型付きCPU評価を含むframe全体の一回実行と独立出力保持を提供しない。

## 決定

GraphicsDeviceSessionの同じ台帳へ宣言とownerを集め、frameの実行権を最初のawait前に一回だけ消費する。全体構造を先に固定し、実GPU完了を挟む区間ごとに準備・実行し、独立画像は実行前の予約と成功後の使用leaseで保持する。

### 利用者の変更前・変更後

変更前は基準コミットのRenderGraph.Compileと明示queue送信をアプリが接続し、CPU依存はアプリの制御フローで管理する。変更後は同じCPU正規化・GPU効果・CPU調整を一つの宣言として登録し、全区間を一回のframe実行で進める。

~~~csharp
using Lumyte.Graphics.RenderGraph;

// 変更前：基準コードのcompileだけでは後段CPU評価まで登録できない。
// graphの宣言と資源使用条件は構築済み。compile済ownerを回収台帳へ登録する。
var compiled = graph.Compile();
// 個別prepare・native記録・明示Submit・完了後のCPU調整はアプリが接続する。
~~~

### CPUとGPUを混在させた場合の変換

CPUがGPU結果を読む箇所を明示Download境界にし、実GPU完了後にCPU値を公開して次のGPU区間へ進む。

- **CPU値**: `Host<TSchema>`はcanonicalなCPU内容であり、CPU stageがscopeのReadHost等を通して読む。
- **Device値**: `Device<TSchema>`はopaqueなGPU配置・内容version・producer依存である。Graphics能力のReadは宣言を読むだけで、CPU Readによる画素・bytes取得は許さない。
- **転送**: UploadとDownloadは依存DAG上の明示stageである。Deviceを必要に応じて暗黙readbackしたり、GPU効果をCPU処理へ置換したりしない。
- **待機**: 非同期GPU待機中に固定ownerを占有せず、実完了後のmap/copy・必要退役を経てHostを公開する。待機取消しだけでGPU資源を返さない。

実行hostはCPU正規化・Upload・ぼかし・Download・CPU調整・Upload・色調整の宣言を、次の依存順を持つ区間に変換する。

~~~text
初期CPU Normalize
  → Upload → GPU区間0（Blur）→ Submit → 実完了
  → Downloadのmap/copy・producerの必要退役 → Host公開
  → CPU Adjust
  → 次のUploadの値確定 → GPU区間1のPrepare（Tint）
  → Record → Submit → 実完了 → 最終退役
~~~

- **compileする対象**: Declareが後段CPU評価、GPU operator、資源slot・pass・kernel・転送taskの有限manifestを先に登録する。CPU専用factoryは既存processorをdeferred nodeへ包むのを既定とし、初期Normalizeも実行時まで遅延できる。GPU-native factoryは公開IGraphicsStagePlanningFactoryでsymbolic入力からrecipeを宣言する必要があり、Describeの件数上限だけで任意のimperative PrepareAsyncを計画可能とはしない。非対応Graphics stageはbuilder.Compileで拒否し、不透明Runやfallbackにしない。
- **作者の境界**: planning factoryは不変captureとschema/ExtentExprから構造を確定し、実Host結果を読めない。GPU完了後のCPU結果は予約済みpayload/transfer slotと事前ExtentExprの値だけを埋める。未知pass/kernel/edgeの追加はfreeze後に許さず、通常processorが後からGPU宣言をemitする経路を混合templateで使わない。context能力と自由な作者Stageは維持し、GPU recipeの計画可能性を別の明示契約として要求する。
- **登録時の有限性**: inputのschema/extent、Describeの最大値、展開個数・bytesの積和をcheckedで検証し、DAG node・input snapshot・recipe保持の確保前に共通予算を予約する。実値のactual <= compiledを評価時にも検証し、超過で次区間を準備しない。
- **区間ごとの値**: GPUで得た個数などは事前ExtentExprと最大値の範囲で次のallocation/dispatchに使う。CPU結果が揃う前に後段payloadを確定しない。
- **失敗の範囲**: 区間1の失敗は区間0の外部書込みを取り消さない。全体atomic性が必要ならprivate targetと最終commitを明示する。
- **単一区間との区別**: 最初のCPU計算→Upload→GPU完了だけなら一GPU区間である。Download→CPU→Uploadを含む契約を、一回のnative Prepareや一つのopaque callbackで代用しない。

### compile・prepare・実行区間

全体の構造を先にcompileし、CPUがGPU結果を必要とする境界ごとに実行区間（epoch）を分けてprepareする。

- **宣言と解析**
  1. 確保前に予約し、意味論DAGとtemplate invocationを不変captureする。
  2. 初期CPU producerの有限recipeと要求ROI上限を解析・合流してinstanceを確定する。実評価はExecute内とする。
  3. 各instanceを一回Lowerし、出力・外部write・present・KeepAlive・明示CacheCommitをrootとしてcullする。
- **依存と配置**
  1. 型付き依存、RAW/WAR/WAW、painter順を整列し、readbackで区間を切る。
  2. 仮のallocation生存期間とtable groupへPhysicalBindingUseを加え、保持とbindingを再検証する。
  3. 不成立なら合法なgroup分割か非alias配置へ有限回で保守化する。
- **区間の準備**
  1. 現区間のallocation/view/rangeをmaterializeする。
  2. native table登録→実GpuRef/projection→argument payload patchの順に確定する。
  3. Lower時に最大容量を予約したupload/copy taskを埋め、barrier・load/store・記録台帳とnative準備を確定する。
  4. 全準備成功後だけrecord-readyとし、明示実行hostが記録・送信する。
- **記録の制約**: materialize後に未知の資源・edge・taskを追加しない。Recordは登録・allocation・I/Oをせず、開いたencoderは例外時も閉じる。
- **readback境界**: GPU→Download→CPU→Upload→GPUでは実完了、map/copy、producerの必要退役を確認してHost値を公開する。CPU処理後に次区間をprepareする。
- **動的な個数**: GPU結果の個数は事前宣言したExtentExprと最大値内でallocation/dispatchへ適用する。新効果・未知資源を生む構造変更は拒否する。
- **失敗とatomic性**: 後続prepare失敗で先行GPU書込みをrollbackしない。全体atomicな外部出力が必要ならprivate targetと最終commit passを明示し、追加予算を予約する。単一区間のprepare保証を全区間へ広げない。

### frameごとの一回限りの実行

毎回取得したframeに宣言を集め、offscreenの単独実行はframe.CompileAsyncの後、共通plan.PrepareAsyncとplan.ExecuteAsyncで実処理・必要完了まで進める。結果scope返却後にplan.RetireAsyncで回収する。表示との共同送信はGraphicsSubmissionBatchへrecord-only ticketを渡す単一区間経路を使う。

- **統合する処理**: builderの全体Compile→共通planのPrepare→Execute内の必要区間準備→Record/Finish/Submit→実GPU完了確認→必要command退役を順に進める。資源と登録の準備をRecordへ戻さない。
- **高々一回**: 有効なbuilderのCompile入口で、最初のawaitより前にcompile権を原子的に消費する。成功移管後は共通planのSingleUse admissionとrun.Executeの一回claimで実行する。成功後・失敗後・取消し後も同じframeを再実行しない。同時呼出しの敗者と二度目はInvalidOperationExceptionで拒否し、同じ仕事の別Taskを作らない。既に取消されたtokenでの呼出しもframeを消費する。
- **宣言の終了**: Compile開始時に登録済み意味論DAGをsealする。Declareの登録が未完了・失敗なら実行を拒否するが、登録済みdeferred CPU評価が未実行であることは拒否理由にしない。初期CPU値に依存する有界slotを含む有限recipe・解析・Lowerをcompile中に閉じてGPU構造をfreezeし、以後のpass/resource/argument構造追加を拒否する。後段CPU評価は既知slotの値だけを埋める。
- **毎回の取得**: 次の描画にはsession.CreateBuilderで新しいscopeを得る。完了したframeをResetして再使用する方式にはしない。sessionと不変templateは再利用する。
- **低水準との排他**: batchのCompile/Sealは個別Compileと同じbuilderのcompile権を共有し、その後のprivate record継続は移管済compiled stateへ属する。一度Compileした同frameへ二回Compileしたり、Execute中にCompileへ入り直したりできない。compiled/preparedの再利用で再送信する迂回も認めない。
- **正常完了**: Taskの成功は単なる送信受理ではなく、実GPU完了と必要command退役までを含む。使用中のleaseが残る場合は保持規則を優先し、安全に退役できる前に次frameの枠を解放しない。
- **失敗と取消し**: 再実行ではなくDrain・Retire・信頼されたdevice世代退役の回収へ進む。受理不明・送信済未完了・進行中mapのownerをsessionに残す。cleanup失敗で主例外を隠さず、同台帳から回収を再試行する。回収の再試行はframeの実行回数に含めず、compile/submitをやり直さない。
- **戻り値と出力**: 共通ExecuteAsyncは`ValueTask<PipelineResult<PipelineUnit>>`で完了と結果scopeを返す。Plan.Exportの宣言だけを独立した使用leaseの取得と扱わない。独立画像が必要ならExport後・Compile前のframe.ReserveImageExportで保持を予約し、成功後のAcquireUseを使う。手動送信接続には高度な低水準経路を選び、同frameで両実行経路を混在させない。

sourceFrameは取得済みで、同frameの有限入力・独立使用権・全仕事と最終PlanImageのoutputを共通builderへ宣言済みとする。全ownerを取得直後に回収台帳へ登録し、待機中も固定ownerをpumpする。失敗時は開始済み仕事のdrain・実GPU完了・必要退役まで保持する。

利用者は、次frameに残す出力をExport後・Compile前にframe.ReserveImageExportで予約し、明示実行の成功後に独立useを取得する。予約が出力rootをliveにし、最終epochの出力も未materializeのまま最大保持bytesを予約する。

~~~csharp
GraphicsImageExportReservation reservation = sourceFrame.ReserveImageExport(output);
var executable = await sourceFrame.CompileAsync(ct);
using var preparedRun = await executable.PrepareAsync(ct);
using var completed = await executable.ExecuteAsync(preparedRun, ct); // 全epochの実完了と必要command退役。一回claim。
GraphicsImageExportUseLease use = reservation.AcquireUse();
var displayBatch = session.CreateSubmissionBatch(maximumSegments: 1);
InteropImageLease image = displayBatch.AcquireImage(use); // 成功時だけuse権を移管。
await reservation.RetireAsync(); // useの独立pinは維持。最後のuse返却でallocation回収。
completed.Dispose();
preparedRun.Dispose();
// displayBatchから独立useが返るまでplan/frame退役は保留する。
~~~

予約ownerはbuilder.Dispose/plan退役後も独立してallocation/view/registrationとretained予算を保持する。利用者は予約をRetireAsync（または安全に退役可能な固定owner上でDispose）し、未移管useも返す。batch移管済useはbatchが返す。予約破棄をGPU完了証明にせず、未完了・失敗・取消し・受理不明ではValue/AcquireUseを拒否する。sessionは未回収ownerと予算をdrainまたはtrusted proofによる回収まで保持し、強制freeしない。予約返却失敗も同台帳で成功済cleanupをskipして再試行する。所属は同frame・世代・producerで照合し、失効scopeと二重公開を拒否する。全開始taskをdrainし、失敗ownerと予算を再試行可能な台帳へ保持する。

明示Compile経路もframe.ReserveImageExport(output)をCompileより前に呼ぶ。予約は論理出力・最終producer/epoch・最大extentと保持予算を固定し、未知・dead/foreign outputを拒否する。共通plan.PrepareAsyncはCoreのPreparedPipelineRunを一回発行するだけで、予約からView/Description/state/versionはまだ読めない。plan.ExecuteAsyncが全epochの実完了と必要command退役を確認した後に、reservation.Value/AcquireUseを許す。

独立useはallocation/view/registrationとretained予算をpinする。元予約を返してもuseの保持は失われず、AcquireImage(use)成功時だけ既知identity/range/state/versionと使用権がbatchへ一回移る。失敗時はcallerが保持し、全consumer退役と最後のuse返却後にだけsource資源を返す。待機取消し・受理不明では公開せず、sessionの回収台帳へownerと予算を保持する。

### 結果scopeとplan退役の順序

Compile成功直後のbuilder.Disposeは非所有であり、以下のplan/run/結果の退役順とは独立である。予約と独立useは内部compiled/session ledgerをpinし、builderを再度退役する操作を必要としない。

Execute成功は実GPU完了と必要command退役までであり、返したPipelineResultやprepared runが生存する間にcompiled stateを退役済みとはしない。正常時はCompile→Prepare→Execute→結果消費→result.Dispose→run.Dispose→plan.RetireAsyncの順とする。export/useの独立pinが残る場合はその資源と保持予算を引き続き台帳へ残し、全consumer返却後に最終回収を再試行する。失敗・取消し時は同じ台帳でdrain・cleanupを再試行し、Dispose順を強制freeへ転用しない。

### 完了・cache公開・退役

実GPU完了とcommand退役を証明した後にだけ、最終内容をcacheへ公開しownerを返す。

- **状態とticket**: 準備・記録・送信受理・GPU完了・command退役を分ける。ticketをplan、device世代、正確なcommand identity、producer集合へ結び付ける。stage・effect・RenderGraph入口は独自送信せず、待機取消しをGPU取消しと扱わない。
- **受理不明と回収**: Submit受理不明なら依存owner・table・payload・予約を隔離する。既知submissionのDrainと信頼されたdevice世代退役証明による回収を区別する。証明なしの安全な有限時間回収は保証せず、cleanup失敗を同owner台帳へ残し成功済み返却を繰り返さず再試行する。
- **cache候補**: 最終ResourceVersion/view、必要producer集合、実行区間、allocation/payload/registration lease、意味論・artifact keyを保持する。候補化だけでliveにせず、cache生成目的はCacheCommitを明示rootにする。途中producerだけliveの場合や後段のalias上書き時は公開しない。
- **公開条件**: 全必要producer成功、実GPU完了、command退役、最終内容とregistration保持が揃ってから一transactionでResidentへ公開する。部分record失敗・受理不明・cleanup失敗は公開しない。区間ごとの一部成功公開は独立候補を明示したpolicyだけ許し、既定は全体成功とする。
- **keyと予算**: CPU内容cache、配置依存geometry、sample coverage、paint plan、GPU常駐資産、完成画像を分ける。結果に必要なtransform/DPI/sample/color、palette/foreground、背景と資源publication、artifact/device世代だけをkeyに含める。保持量・実行回数・同時peakを別計上し、全in-flight/cache共通ledgerで追加・確保前に予約する。

### 契約と API 差分

以下は固定基準コミットに対する提案宣言であり、基準実装の機能とは扱わない。既存wire ABIと借用allocationの所有権は維持し、呼出し側も新しい宣言・所有契約へ移行する。

公開宣言は共通のGraphics境界へ集約し、ここでは動作と利用順を定める。

## 検討した代替案

- 独立した実行器をadapterで接続する: 既存の実装境界を保てるが、効果実装、資源配置、table確定、完了判定の分散が残るため選ばない。

## 結果と影響

GraphicsDeviceSessionの同じ台帳へ宣言とownerを集め、frameの実行権を最初のawait前に一回だけ消費する。全体構造を先に固定し、実GPU完了を挟む区間ごとに準備・実行し、独立画像は実行前の予約と成功後の使用leaseで保持する。

- **混合計画の受入条件**: Host root→Declare→symbolic final→Export→Executeの順で、Declare中にGPU awaitも実Host読出しも起きないことを確認する。初期CPUとDownload後CPUの双方をdeferし、実GPU完了→Download Host公開→CPU Adjust→Upload→次Prepareを一回のframe claimで進める。Core Buildの一般型/schema/Describe上限検証と、Declare/最終Graphics Compileのbackend適合検査を分離し、非plannable Graphics factoryをprocessor開始前に拒否、freeze後の未知pass/kernel拒否とchecked予約を検証する。
- **失敗の受入条件**: 部分prepare/record失敗、後続区間失敗、待機取消し、送信受理不明、device世代退役、export/cache eviction、cleanup再試行を検証する。共通plan.ExecuteAsyncの二度目・同時呼出し・手動Compileとの競合、失敗/取消し後の再実行拒否と正常完了後の新frame取得も検証する。
- **短い通常exportの受入条件**: 最終epochのsymbolic outputをframe.ReserveImageExportで実行前にroot化・保持予約し、一回のExecute成功後だけAcquireUseできる。予約返却後も独立useが保持され、AcquireImage(use)成功時のみ既知metadataと使用権がbatchへ移る。失敗・取消し・受理不明時は未回収ownerと予算をsessionに残す。
- **独立exportの受入条件**: 後段epochの最終出力をExport後・Compile前にframe.ReserveImageExportで予約し、共通Execute成功後だけreservation.AcquireUse()で独立ownerを取得できる。初期Prepareと実行claimは各一回、後段準備はその実行内で進み、GPU完了/command退役前のValueを拒否する。AcquireUse後に元exportを返しても内容を保持し、表示batchへの一回移管・incoming access/state/version一致・consumer退役後の返却とsource回収を確認する。通常ImportImageでも状態情報欠落・未知状態を拒否する。
