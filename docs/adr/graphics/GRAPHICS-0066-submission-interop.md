# ADR-GRAPHICS-0066: 直接commandと構造化frameを同じ送信台帳で結合する

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`

## 背景

native commandを直接記録する作者は、構造化された描画と同じtargetを使いつつ、自分の記録方式を残したい。基準コミットのsrc/Graphics/Lumyte.Graphics.Abstractions/IGraphicsQueue.csは明示Submitを提供するが、複数systemの資源versionと受理不明時の共同回収を管理しない。

## 決定

有限manifestを持つ直接segmentと構造化frameを同じbatchへ登録し、全体の依存と境界barrierを解決してから記録する。実Submitの正確なcoverageとreceiptをbatchが一度だけ所有し、GPU完了とsurface releaseを分離して回収する。

### 利用者の変更前・変更後

変更前は基準コミットのIGraphicsQueue.Submit(QueueSubmitDesc)で完成command列を直接送る。呼出し側が全参照と完了handleを保持し、部分失敗でも解放可能と証明するまで台帳へ残す必要がある。

~~~csharp
using Lumyte.Graphics.Abstractions;

// commandsは全参照を保持し、記録・Finish済み。waits/signalsも同device。
IGraphicsSubmission submission = device.Queue.Submit(new QueueSubmitDesc
{ CommandBuffers = commands, WaitSemaphores = waits, SignalSemaphores = signals });
await submission.WaitAsync(ct); // 取消しはGPU完了ではない。
// 成功確認後、commandを依存資源より先に返し、submissionを一回解放する。
// 途中例外ではownerを台帳に保持して回収を再試行する。
~~~

変更後は同じcommandをmanifest付きsegmentとして登録し、共通builderで宣言したstructured frameも同じbatchへ加える。batch自体はsessionが失敗時も保持する。

### 直接command bufferと共通計画の共存

GraphicsPipelineBuilderはsurfaceを持たない一回限りのGPU仕事scopeとし、表示アプリの共同送信hostが有限個のsegmentを同じ台帳へ登録して送信する。

- **二種類の記録**: 共通builderへ宣言したGPU仕事はstructured IRとして記録する。直接command bufferを使うsystemは実際のIGraphicsCommandBufferへ記録でき、その算法を共通builderへ書き換える必要はない。直接記録はIR内の不透明な実行nodeではなく、別のfinished bufferを持つ明示interop segmentである。
- **共同host**: アプリがGraphicsSubmissionBatchを組み立て、surface acquire、segment順、共有資源のversionと状態、実Submitとreceipt、Present、GPU完了、surface release、退役を統括する。batchはsessionの同じidentity・予算・回収台帳を使う制限境界であり、第二のallocatorやcomponent別送信器ではない。
- **有限manifest**: 直接systemはrecord前に実command identity、device世代、全資源の正規化identity・subresource範囲、read/write、入力と出力version、initialized、entry/exitのstage/access/layout、参照closure、独立使用lease、準備物のownerを申告する。shader-dataの推移的参照、whole-table物理露出、attachment、copy、vertex/index、indirectもclosureへ含める。内部barrierは直接作者の責務、segment間barrierは共同hostだけの責務とし、同じ遷移を双方が挿入しない。
- **検査**: batchは別名をphysical allocation identityへ正規化し、closure不足、未知状態、未保持参照、別世代・別command向け準備、未申告write、重複所有、上限超過を記録前に拒否する。未知callbackを安全認定しない。native作者の完全申告は契約であり、任意nativeコードのGPU挙動を静的証明するsandboxではない。
- **状態と順序**: 全manifestとstructured宣言のimport/exportを先に固定し、全体のRAW/WAR/WAW、旧version保持、entry/exit状態を一度だけ解決してからbound recordへ入る。同queue順序だけでメモリbarrierが不要とはしない。境界barrierはhost所有のbridge bufferへ記録し、実command列の一部に含める。cross-queueは明示syncと所有移管が必要であり、本節の単一queue batchでは拒否する。
- **外部との授受**: 資源はexport/acquire leaseで渡す。leaseには内容version・producer依存・状態・範囲・世代と保持責任を含める。未送信の予約からqueued/in-flight、command退役までalias再利用・破棄を禁止する。外部allocationは借用し、allocation ownerを二重移管しない。共通管理componentの独立allocator/table禁止は継続するが、直接systemが既に所有するnative資源・tableの使用leaseを検証して受け入れることは禁止しない。

~~~text
raw scene ── finished CB A ─┐
                          │ entry/exit・version・closureを共同台帳へ登録
共通builderのstructured frame ─┼─ structured IR → Compile/Prepare → finished CB B
raw debug overlay ─ CB C ─┘
    → A → bridge → B → bridge → C → Present状態へのbridge
    → Queue.Submit(全buffer, acquire wait, render-done signal) 一回
    → receiptを全segmentへ一度だけ接続 → surface.Present(render-done)
    → GPU完了 と surface release → command-first退役
~~~

record-only経路はbatch Compile/Sealでbuilder compile一回権を消費したprivate compiled stateの継続であり、送信せずに共同hostへ所有ticketを渡す。

- **RecordForSubmissionAsync**: このメソッドは移管後のprivate compiled stateの内部coordinatorに属し、public builderの実行メソッドではない。 Sealによる全体Compileを経て、当該segmentのPrepare・Record・Finishを行い、finished buffer列と解放可能なownership ticketを持つPreparedSubmissionSegmentを返す。Submit・Present・CPUのGPU完了待機を行わない。失敗・取消しでも再実行できず、部分ownerはsession台帳に残す。
- **計画とstructured記録の入口**: raw明示経路の公開batch.SealAsyncは、最初のawait前にbatchと全builderを一回だけclaim/freezeする。全manifest・初期状態・境界barrierを検証し、全segmentの既知command-local native準備と、structured segmentのPrepare/Record/Finishを完了してから返る。内部RecordForSubmissionAsyncはこの呼出しの唯一の継続であり、別の公開操作を待たない。単一queue・単一epoch・実値確定済recipeだけを受け入れ、未評価CPU StageやGPU完了待ちを必要とする構成は実効果前に拒否する。CPU Stage評価・Submit・Present・GPU waitは行わない。
- **排他とdirect記録**: Sealと通常CompileAsyncはbatchの同じatomic一回権で競合し、二回Seal、二回Compile、混用、sealed builderの再Compileを拒否する。Seal成功後にだけ各RecordDirectAsyncを一回呼び、準備済closureで同期record/Finishする。再prepare、同segment二回record、freeze後manifest/version追加を拒否する。structured記録はSeal成功時に既に完了しており、全direct記録も成功してからCommandBuffersを公開し、Submitへ進む。通常のwhole-batch Compile→共通Prepare→Execute経路ではCompile/Prepareはrecordせず、Execute内部の同じcoordinatorが一回だけ準備・全record・実Submit・実完了まで進める。個別plan.Executeを先にawaitする構成にしない。

- **送信試行前の移行**: batch.Submitは正確な順序付きcommand列、expected segment coverage、device/queue/epochを検証し、全参加ticketを原子的にsubmit-attempted/quarantineへ移してから実Queue.Submitを呼ぶ。例外で受理が不明でも全ownerを保持する。戻り後のAttachだけを安全境界にしない。
- **receipt**: 一回の実Queue.Submit成功で得たIGraphicsSubmissionはbatchだけが所有する。batchはQueue受理で得た実receiptを内部attachより先に自身の台帳へ保存してKnownSubmittedへ移す。attachが例外になってもreceiptと正確なcoverageを失わない。内部attachは全対象ticketへ一度だけ行い、subset・別buffer・二重attach・同ticketの再送信を拒否する。segmentはreceiptの借用参照だけを持ち、IGraphicsSubmissionを個別Disposeしない。submit前に全attach予約を済ませ、受理後の接続失敗でもbatchからownerを失わない。
- **退役**: 実submissionと全commandの完了後（表示imageの使用leaseはhostがsurface releaseも確認した後）、全segmentとbridgeのcommandを先に退役し、共有submission handleを一回解放してからprepared/table/view/allocation/import/frameの順で返す。exportが残れば必要ownerを保持する。未送信ticketはAbortAsyncで安全に返せるが、送信試行後は実完了または信頼されたdevice世代退役証明まで返さない。cleanup失敗は同台帳で再試行する。
- **単独経路**: offscreenの共通plan.ExecuteAsyncも同じsegment/ticket/receipt内部機構を使い、必要epochごとのSubmit・Waitと最後の退役まで行う。複数epochでもframeのclaimは一回であり、内部RecordForSubmissionAsyncを同frameへ繰り返し呼ばない。surface acquireやPresentは所有しない。同frameでExecuteと共同送信を混在させない。
- **複数epochの範囲**: 本節の共同batchとRecordForSubmissionAsyncは単一GPU epochだけを受け入れ、GPU→Download→CPU→Upload→GPUを含むframeは送信・記録前に拒否する。複数epoch契約を一回Submitへ圧縮しない。その仕事は別のoffscreen frameの単独実行で各epochを完了し、明示export leaseを保持して、新しい単一区間の表示frameへimportする。各frameのclaimは高々一回である。準備という名前のメソッドに隠れたSubmitを入れない。独立exportが必要なoffscreen仕事は、Export後・Compile前にsourceFrame.ReserveImageExport(output)で保持を予約し、Execute成功後だけAcquireUseする。AcquireImage(use)成功時に既知identity/range/state/versionと使用権をbatchへ一回移管し、失敗時はcallerが保持する。予約を返しても独立useのpinは残り、consumer command退役と最後のuse返却までsource資源を回収しない。Executeの完了だけでは未予約出力の保持権を取得しない。

直接作者は、頂点bufferを更新したAの後継versionをBの入力へ渡す。batchは画像と同じledgerでphysical identity、subrange、element type、stride、version、writerとcoverageを検証し、read-only segmentからのOutputやforeign/stale handleをRecord前に拒否する。

~~~csharp
InteropBufferLease<Vertex> vertices = batch.AcquireBuffer(vertexBuffer, vertexUse,
    vertexRange, incoming, contentVersion);
// commandsA/Bは未記録・準備済み。closureとownersは全物理参照と独立使用権。
var a = batch.AddDirect(new DirectSegmentSource { Commands = commandsA,
    Uses = [new(vertices.InitialVersion, vertexRange, InteropAccess.WriteDiscard, copyEntry, copyExit)],
    ResourceClosure = [vertices, ..closureA], UseOwners = ownersA, Record = recordA });
InteropBufferVersion<Vertex> updated = batch.Output(a, vertices);
var b = batch.AddDirect(new DirectSegmentSource { Commands = commandsB,
    Uses = [new(updated, vertexRange, InteropAccess.Read, vertexEntry, vertexExit)],
    ResourceClosure = [vertices, ..closureB], UseOwners = ownersB, Record = recordB });
// recordAが更新し、recordBがその頂点を描く。全manifest登録後にSealAsyncし、各segmentをRecordDirectAsyncしてから、正確なCommandBuffersを明示Submitする。
~~~

直接systemのRecordは、次のように実commandのencoderを操作する。これは共通IRに保存するcallbackではなく、Seal済の別segmentを記録する作者コードである。

~~~csharp
// directSources.Sceneが返すsourceの構成例。ここは固定owner上で呼ばれる。
// sceneCommandsはこのtarget view用にPrepareRender済みの未記録command。
// scenePass/pipeline/state/table/argumentsと全準備ownerは起動資源から明示供給する。
// otherUses/closure/useOwnersはそれら全参照を列挙済みの有限・不変配列。
DirectSegmentSource Scene(InteropImageLease target)
{
    var attachment = new InteropState(
        new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite),
        TextureState.ColorAttachment, Initialized: false);
    return new DirectSegmentSource
    {
        Commands = sceneCommands,
        Uses = [new(target.InitialVersion, target.Range, InteropAccess.WriteDiscard,
            attachment, attachment with { Initialized = true }), ..otherUses],
        ResourceClosure = [target, ..closure],
        UseOwners = useOwners,
        Record = commands =>
        {
            IRenderEncoder encoder = commands.BeginRenderPass(scenePass);
            try
            {
                encoder.SetPipeline(scenePipeline);
                encoder.SetRenderState(sceneState);
                encoder.SetArgumentTable(sceneTable);
                encoder.SetArguments(sceneArguments);
                encoder.SetViewport(sceneViewport);
                encoder.SetScissor(sceneScissor);
                encoder.Draw(vertexCount: 3);
            }
            finally { encoder.End(); } // 例外時もencoderを閉じ、未送信仕事は回収する。
        },
    };
}
~~~

- **例の省略**: shaderのSceneArguments型と初期artifact、viewport/scissorの値は描画内容固有なので省略する。scenePassはtarget.Viewをclear/storeするattachmentであり、overlay側は直前versionをReadWriteとしてloadする。独立な準備中失敗にもアプリ台帳でsceneCommandsと部分ownerを保持し、AddDirect成功でのみbatchへ移管する。native作者はtable物理closureを省略してよいわけではない。

共有identityと取得初期状態はbackendが実allocationから発行し、利用者がobject参照やview名で別名を推測しない。CopyFromは元の型付きbufferを保った代替codec転送であり、RootParameter・ShaderTypeName・TransferSize・ReferenceCountを事前照合し、writerの領域と完了を検査する。Upload mapping中だけ書込み、記録前にUnmapする。

### 通常実行とnative escapeの区別

通常のstructured frameは共通plan.PrepareAsync→plan.ExecuteAsyncだけを公開実行境界とする。RecordForSubmissionAsyncとfinished-command ticketは内部backend接続であり、利用者が別のpipeline executorとして呼ばない。raw command/batchの明示interop APIは高度なnative escapeとして保持する。

共同batchを通常の共通実行へ含める場合は、全frame・direct manifestを登録してbatch.CompileAsyncから閉じたSingleUseの共通planを得る。Prepareは有限予約と既知準備だけを行い、Executeの内部coordinatorが全segmentの記録・実Submit・実GPU完了待機を進める。個別plan.Executeを順にawaitして未送信batchのSubmitを待つ循環を作らない。Execute成功は単なるrecord-readyでも受理でもなく実完了であり、Present/surface releaseだけはapplicationが明示する。単一GPU epoch制限とcrossQueue非対応は維持し、複数epoch offscreenは独立export後に新表示frameへimportする。

次は同じmanifest登録を終えた新しいbatchを通常経路で実行する提案APIの例である。このbatchへSealAsyncやRecordDirectAsyncを重ねて呼ばない。個別planのExecuteを先にawaitせず、全segmentの実Submitと完了はwhole.ExecuteAsyncの内部coordinatorへ任せる。正常時だけの返却順を示し、失敗時は同じbatch/session台帳でownerを保持する。この最小例はsurfaceを含まないoffscreen batchとする。取得surfaceを含む場合は、native hostがPresentとsurface release完了確認を別途明示し、surface pinを返してからplan退役へ進む。

~~~csharp
using Lumyte.Pipelines;
using Lumyte.Graphics.Planning;

using var whole = await batch.CompileAsync(ct);
using var wholeRun = await whole.PrepareAsync(ct); // CPU Stage評価・Submitなし。
using var wholeResult = await whole.ExecuteAsync(wholeRun, ct); // 全record・実Submit・実完了。
wholeResult.Dispose();
wholeRun.Dispose();
await whole.RetireAsync();
~~~

### 契約と API 差分

以下は固定基準コミットに対する提案宣言であり、基準実装の機能とは扱わない。既存wire ABIと借用allocationの所有権は維持し、呼出し側も新しい宣言・所有契約へ移行する。

公開宣言は共通のGraphics境界へ集約し、ここでは動作と利用順を定める。

- **所有の一意性**: AcquireImage/AcquireBufferの使用権は共通ledgerへ一回移す。frameのimportは制限viewを借り、同じIDisposableをframeとbatchへ別々にOwnしない。DirectSegmentSource採用失敗時は呼出し側がownerを保ち、成功後はbatchだけが回収する。frame作成直後の失敗もsessionが保持する。
- **manifestと実記録**: DirectResourceUseは入力versionと境界状態を記述し、AddDirectがwriteの後継versionを一度だけ発行する。Outputはその登録結果だけを返す。entryへの遷移はbridgeが行い、raw recordはentryから開始してexitを満たす。準備済tableの全参照と実commandへの束縛はSeal前に検証し、宣言不能なら記録を始めない。

## 検討した代替案

- 直接systemも全てStageへ書き換える: structured解析を統一できるが、実commandの独自記録能力と正常な外部interopを失う。有限manifestを持つ別segmentと共同hostを選ぶ。

## 結果と影響

有限manifestを持つ直接segmentと構造化frameを同じbatchへ登録し、全体の依存と境界barrierを解決してから記録する。実Submitの正確なcoverageとreceiptをbatchが一度だけ所有し、GPU完了とsurface releaseを分離して回収する。

- **共同送信の受入条件**: raw scene→Graph postprocess→2D UI→raw overlayで同じ取得targetの内容を継承し、正確な全command列を一回のQueueSubmitDescで送る。別名/subresourceのRAW/WAR/WAW、incoming access、initialized/version、境界barrierと旧version保持を検証し、shared owner・予約・allocatorを二重化しない。
- **ticketの受入条件**: 実Submit前の全参加者隔離、受理不明、attach途中失敗、wrong/subset command、coverage不足、二重attach/Submit、同frameのCompile/Execute/record競合を検証する。複数bufferのreceiptを一つだけ所有し、command-first退役とcleanup再試行でもsubmissionを二重Disposeしない。
- **回収状態の受入条件**: Queue受理後attach失敗でもbatchがreceiptを保持してKnownSubmittedと判定する。未試行Abort、unknown trusted proof、既知receipt実完了、surface release独立、成功済cleanupのskipと再試行を確認する。
- **境界の受入条件**: 不完全なraw closure、未知state、未保持参照、別command向けnative準備をrecord前に拒否する。directの任意GPU挙動を静的に証明したとは扱わない。複数epochの共同batchとturn寿命のBrowser表示を入場前に拒否し、offscreen複数epoch→明示export/importの別frame表示を検証する。cross-queueを同queue順序で代用しない。
