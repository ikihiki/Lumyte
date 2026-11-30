# ADR-GRAPHICS-0069: 有限slotと固定owner pumpで表示ゲームループを駆動する

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`

## 背景

表示アプリの作者は、非同期GPU準備を待ちながら入力・simulation・固定ownerの配送を止めずに進めたい。基準コミットのsrc/Graphics/Lumyte.Graphics.Abstractions/IGraphicsSurfaceFrame.csでは、GPU完了とnative表示releaseを呼出し側が別々に確認する。

## 決定

有限slotへ取得image・semaphore・batch・開始済Taskを保持し、coordinatorがturnを進めながらowner phaseをpumpする。Submit受理直後にPresentし、実GPU完了とsurface releaseを確認してからslotを返す。

### 利用者の変更前・変更後

変更前は基準コミットのQueueSubmitDesc、IGraphicsSubmission.WaitAsync、IGraphicsSurfaceFrame.Present/WaitForReleaseAsyncをアプリが直接接続する。次は取得成功後の一slotだけの抜粋であり、Submit受理不明・待機取消しではcommand、surface、semaphoreを回収台帳へ残す。初期化・pumpと失敗時回収はこの抜粋では省略する。

~~~csharp
using Lumyte.Graphics.Abstractions;

// surfaceはacquire済み。commandsはこのimageへの遷移を含め記録・Finish済み。
IGraphicsSubmission submission = device.Queue.Submit(new QueueSubmitDesc
{
    CommandBuffers = commands,
    WaitSemaphores = [new() { Semaphore = acquire, Stages = waitStages }],
    SignalSemaphores = [renderDone],
});
SurfaceStatus status = surface.Present([renderDone]); // CPU完了待機より先。
await submission.WaitAsync();
await surface.WaitForReleaseAsync();
// ここまで成功した後だけcommand-firstでownerを返す。
foreach (var command in commands) command.Dispose();
submission.Dispose();
surface.Dispose();
// 上の途中失敗で一律Disposeするfinallyは置かず、台帳から回収を再試行する。
~~~

変更後も明示同期は維持し、受理状態の正本とGPU側回収をbatchへ移す。以下は提案APIを使う同じnative表示の全体フローである。

### ゲームループへの組込み

アプリは表示用slotを有限数だけ所有し、非同期prepareとイベント・simulation・owner pumpを並行させ、明示Submit直後にPresentを要求してから完了を回収する。

- **起動時**: device/surface/swapchain、ExecutionRuntimeへのGraphicsExecutionModule登録と開始を完了する。session、artifact、sampler、アプリが構築した不変templateとrendererはloop外で保持する。描画もsurfaceも持たないCPU-only Pipelineにはsession・GPU・ExecutionRuntimeを要求しない。
- **上限**: native表示の既定は一slotである。複数slotを選ぶなら有限上限、予算、frame間競合を明示する。slotにはacquired frame、acquire/render-done semaphore、batch、snapshot、context binding、開始済Taskを保持し、最後の回収まで空けない。未完了snapshotや仕事を無制限にqueueしない。
- **thread**: 宣言と送信の開始はExecution handlerの外にあるアプリcoordinatorが行う。native操作はgraphicsOwner.InvokeAsyncで固定ownerへ渡す。handler内で再入pumpしない。ConfigureAwait(false)をwindow thread復帰保証にしない。
- **表示同期**: backendごとのbinary同期能力を構築時に検査し、logical同queue順序しかない経路をnative semaphore保証へ昇格させない。QueueSubmitDescのWaitSemaphoresへacquire信号、SignalSemaphoresへrender-done信号を明示する。surface.Present([renderDone])はSubmit受理直後、CPUのGPU完了待機より前に行う。Present状態へのExportはPresent呼出しではない。receipt、submission完了、surface release、実表示時刻は別の事実である。
- **対応範囲**: 下の取得→非同期prepare例は、取得imageをawait越しに保持できるnative backendだけを対象とする。turn寿命のBrowser表示はこの共同表示APIでは未対応として入場前に拒否する。基準コードの src/UI/Lumyte.UI.Application/UiHostPresenter.cs が行う取得前offscreen準備と同turn最終記録・Submit・Presentを、同turn中のawait再開で代用しない。Browserに必要なresolved targetへの遅延束縛・同期最終record境界は本ADRで提供しない。offscreen処理の可否とBrowser表示の可否は別に判定する。

~~~text
起動: runtime/module接続・開始 → session/template/routes/renderer → 有限slot
各turn: window入力 → simulation → owner phase pump → 完了済Taskの観測
  slotが空: 不変snapshot → native acquire → 全segment宣言・Seal
    → 非同期prepare/record（この間もturnとpumpを継続）
    → 一回のbatch Submit(acquire wait / render-done signal)
    → 明示Present(render-done) → GPU完了 と surface release
    → command-first退役 → slotを空ける
停止: 新規入場停止 → 開始済Taskを全観測/drain → 世代別回収 → owner停止
~~~

次のC#は変更後の公開境界を使うnative host例である。AppSlotはアプリの所有権台帳entryで、下記のフィールドを持つ。PrepareMixedAsyncはアプリのraw明示経路関数であり、値確定済・単一queue/epochのGPU recipeだけを受け入れる。ここで渡すpostEffectとrendererにも未評価CPU Stageを含めない。通常のCPU decoder/Scan/Selectをdeferする構成はraw Seal経路でなくwhole-batch Compile→共通Prepare→Executeへ渡す。raw scene、Graph postprocessと2D UI、raw overlayを同じslot.Batchへ登録し、Sealで全native準備とstructured segmentのRecord/Finish、続く二つのRecordDirectAsyncでdirect segmentのRecord/Finishまでを行う。送信やPresentは行わない。AcquireSurfaceImage成功直後にonSurfaceRegisteredを呼び、GraphicsContextFactoryはbatch.Ownへ一回移管する。各direct sourceは同deviceの未記録commandと有限closure、準備ownerを持ち、AddDirect成功時だけ移管する。AddBuilderは同frameの最終PlanImageから後継interop versionを返す。Seal後のrecordは単一epoch限定であり、SubmitやGPU待機を含まない。

~~~csharp
using System;
using System.Threading.Tasks;
using Lumyte.Execution;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.Drawing2D;

// アプリのdata。binary semaphoreはdeviceで作成済み、同deviceで未使用。
sealed class AppSlot
{
    public required IGraphicsSemaphore Acquire;
    public required IGraphicsSemaphore RenderDone;
    public IGraphicsSurfaceFrame? Surface;
    public GraphicsSubmissionBatch? Batch;
    public Task? Work;
    public SurfaceStatus AcquireStatus;
    public SurfaceStatus? PresentStatus;
    public bool Quarantined;
    public bool SurfaceRegistered; // batchの存在とは別に登録成功を記録する。
}

async Task DrawNativeAsync(AppSlot slot, DrawingSceneSnapshot2D snapshot)
{
    slot.SurfaceRegistered = false;
    ValueTask<SurfaceAcquireResult> acquiring = default;
    await graphicsOwner.InvokeAsync(() =>
        acquiring = swapchain.AcquireNextFrameAsync(slot.Acquire, admissionToken));
    SurfaceAcquireResult result = await acquiring;
    slot.Surface = result.Frame; // 成功leaseは次の失敗点より前に台帳へ登録。
    slot.AcquireStatus = result.Status;
    if (result.Frame is null) return;

    slot.PresentStatus = null;
    slot.Batch = session.CreateSubmissionBatch(maximumSegments: 3);
    await PrepareMixedAsync(slot.Batch, slot.Surface, snapshot,
        () => slot.SurfaceRegistered = true, admissionToken);
    await graphicsOwner.InvokeAsync(() =>
    {
        slot.Batch.Submit(new QueueSubmitDesc
        {
            CommandBuffers = slot.Batch.CommandBuffers, // bridgeも含む正確な順序列。
            WaitSemaphores = [new() { Semaphore = slot.Acquire,
                Stages = slot.Batch.AcquireWaitStages }],
            SignalSemaphores = [slot.RenderDone],
        }); // 全参加者を試行前に隔離、成功receiptを一回attach。
        slot.PresentStatus = slot.Surface.Present([slot.RenderDone]);
    }); // SubmitとPresentの間にawaitや取消し点を入れない。
    await slot.Batch.WaitForCompletionAsync();
    await slot.Batch.WaitForSurfaceReleaseAsync(slot.Surface);
    // 固定ownerへsurface.WaitForReleaseAsyncを配送し、別のrelease証明でpinを返す。
    await slot.Batch.RetireAsync(); // command→共有receipt一回→依存owner。
    await graphicsOwner.InvokeAsync(() => slot.Surface.Dispose(), cleanup: true);
    slot.Surface = null;
    slot.Batch = null;
}

// runtime登録・開始とtemplate/routes構築はloop外。専用TemplateBuilder自体はsession/deviceを要求せず、GPU sessionは挿入先builderを作る前に用意する。
var session = new GraphicsDeviceSession(graphicsOwner, device, graphicsBudget);
// drawingTemplateはアプリが構築・供給し、全利用frameのdrainまで保持する。
var renderer = new Renderer2D<IGraphicsStageContext>(session, drawingTemplate);
AppSlot slot = nativeSlot; // default上限は一つ。snapshotはWorkとbatchが保持する。
bool admit = true;
while (!ExitRequested())
{
    PollWindowEvents();
    AdvanceSimulation();
    runtime.PumpHostLifecycle(64, TimeSpan.FromMilliseconds(2));
    runtime.PumpJobs(64, TimeSpan.FromMilliseconds(2));
    runtime.RunHostPhase(graphicsOwner.HostPhase, 64, TimeSpan.FromMilliseconds(2));

    if (slot.Work is { IsCompleted: true })
    {
        try { slot.Work.GetAwaiter().GetResult(); } // 完了済みだけを観測。
        catch (Exception error)
        {
            slot.Quarantined = true;
            admit = false; // このsurface/device世代だけの入場を止める。
            ReportGraphicsFailure(error);
        }
        slot.Work = null; // ownerとslot予約は回収成功まで残す。
        if (slot.AcquireStatus is SurfaceStatus.Outdated or SurfaceStatus.Lost or SurfaceStatus.DeviceLost
            || slot.PresentStatus is SurfaceStatus.Outdated or SurfaceStatus.Lost or SurfaceStatus.DeviceLost)
            admit = false; // 回収・再構成が済むまで、この世代に再入場させない。
        if (slot.AcquireStatus == SurfaceStatus.Suboptimal || slot.PresentStatus == SurfaceStatus.Suboptimal)
            admit = false; // この例は安全側で停止し、全image返却後の再構成へ進む。
    }
    if (admit && slot.Work is null && !slot.Quarantined && IsDrawable())
        slot.Work = DrawNativeAsync(slot, CaptureImmutableScene());
    WaitForEventOrWorkWithFiniteTimeout(); // GPU fenceの同期waitではない。
}
// 終了時もturn/pumpを続け、開始済Workを観測し、下記の順で回収する。
// 回収失敗時はslot/session/runtimeを保持。using/finallyで強制解放しない。
~~~

- **アプリの接続点**: ExitRequested/PollWindowEvents/AdvanceSimulation/CaptureImmutableScene/IsDrawableは入力・時間・不変snapshot処理、ReportGraphicsFailureは障害通知、WaitForEventOrWorkWithFiniteTimeoutはwindow/owner仕事で起床する有限待機である。PrepareMixedAsyncは上記の宣言・Seal・recordだけを行う。GPUの送信・表示操作を未定義の描画一括helperへ隠さない。contextsとsnapshotはbatchの使用ownerとして登録し、開始済prepare taskを全てdrainする。
- **待機中**: 入力、simulation、Execution phaseのpumpを続け、不完了Taskをowner上でGetResultしない。唯一のpump全体を未完了awaitの後ろへ置かない。独立owner pumpを持つ非owner coordinatorならawaitできる。HostPhaseはnative配送用でありゲームUpdateを自動実行しない。
- **snapshot**: simulationが進んでも入場済snapshot、upload、cacheを変更しない。入場前に最新snapshotを選べるが、受理済GPU仕事は捨てない。同frameのreadback依存CPU処理だけは実完了を待ち、前回結果を次tickへ渡すなら明示versionと遅延policyを使う。

障害と終了ではslotを単なるTaskではなく回収可能なowner集合として扱う。

| 境界・結果 | hostの処理と保持 |
| --- | --- |
| zero-size・Timeout | 新規描画を見送り、イベント・simulation・退役を続ける。取得imageなし。busy waitしない。 |
| acquire Suboptimal | 返されたimageを使用できる。世代の全image解放後に明示再構成する。 |
| acquire Outdated / Lost | imageなしでそのsurface世代の入場停止。全旧image回収後に再構成 / surface再作成する。 |
| acquire DeviceLost | 当該device世代の入場停止。信頼された世代退役と回収を行ってから再作成。 |
| Submit前の失敗・取消し | 開始済全taskをdrainし、取得済imageはWaitForSurfaceReleaseAsyncでnative acquisition releaseを確認し、未送信batchをAbortAsyncで返す。消費済frameを再実行しない。 |
| Submit受理不明 | 全ticket・command・lease・semaphore・surfaceを隔離。再Submitしない。信頼されたdevice世代退役証明が必要。 |
| Submit成功後、Present前の例外 | 既知receiptを保持。GPU完了と取得imageのnative releaseを別々に確認し、不要なPresentを再試行しない。 |
| Present Outdated / Lost / DeviceLost | Present結果だけで解放しない。既知submissionをdrainし、surface releaseまたは信頼された世代退役を確認して対象世代だけを再作成する。 |
| Wait取消し・resize | GPU仕事は残る。slotを保持し待機・回収を再試行。旧image解放前にReconfigureせず、size/format依存計画だけを無効化する。 |
| shutdown | 入場停止→開始済Task観測/drain→既知GPU完了または世代退役→surface release→command-first回収→frame/import→renderer/routes/template→session→swapchain/surface/device→runtimeの順。 |

hostは開始済Workを観測した後、batch自身の状態に基づくDrainOrAbortAsyncで回収を進める。アプリはSubmitの外側の戻りやTask成功から受理を分類せず、重複した送信台帳を作らない。

~~~csharp
async Task RetireSlotAsync(AppSlot slot)
{
    if (slot.Work is { } started)
    {
        try { await started; } // 呼出し前に完了済み。結果/例外を観測して全開始仕事をdrain。
        catch (Exception error) { ReportGraphicsFailure(error); } // 主例外は台帳にも保存。
        slot.Work = null;
    }
    if (slot.Batch is { } active) await active.DrainOrAbortAsync();
    // 受理不明ならここで拒否して保持。trusted proofによるRecover後に再試行。
    if (slot.Surface is { } image)
    {
        if (slot.SurfaceRegistered)
            await slot.Batch!.WaitForSurfaceReleaseAsync(image);
        else // batch作成済みでもAcquireSurfaceImageの登録失敗なら直接releaseを確認。
        {
            ValueTask release = default;
            await graphicsOwner.InvokeAsync(() => release = image.WaitForReleaseAsync(), cleanup: true);
            await release;
        }
    }
    if (slot.Batch is { } batch)
    {
        await batch.RetireAsync(); // GPU側drain/abort済み、surface pin返却後だけ最終回収。
        slot.SurfaceRegistered = false; // pin返却済み。続くsurface.Dispose失敗の再試行は直接release側。
        slot.Batch = null; // ここまでの成功後だけ参照を外す。
    }
    if (slot.Surface is { } released)
    {
        await graphicsOwner.InvokeAsync(released.Dispose, cleanup: true);
        slot.Surface = null;
        slot.SurfaceRegistered = false;
    }
}

// 入場停止後、batchが記録した状態で回収する。
// 待機・回収Taskを同期blockせず、以下のpump継続で完了させる。
Task cleanup = RetireSlotAsync(slot);
while (!cleanup.IsCompleted)
{
    PollWindowEvents();
    runtime.PumpHostLifecycle(64, TimeSpan.FromMilliseconds(2));
    runtime.PumpJobs(64, TimeSpan.FromMilliseconds(2));
    runtime.RunHostPhase(graphicsOwner.HostPhase, 64, TimeSpan.FromMilliseconds(2));
    WaitForEventOrWorkWithFiniteTimeout();
}
cleanup.GetAwaiter().GetResult(); // 失敗時はownerを保持し、再構成/停止を進めない。
~~~

- **再構成との対応**: 上の回収成功後にだけgraphicsOwner.InvokeAsyncからswapchain.Reconfigure(nextConfiguration)を実行し、その配送Taskも同じpumpで完了させる。全slot上限を増やした構成では対象世代の全slot回収を先に行う。Lostなら既存swapchain/surfaceを解放して作り直し、zero-sizeでは新しい正のsizeが決まるまで再構成を始めない。
- **受理不明との対応**: hostはbatch.RecoveryStateでAcceptanceUnknownを確認し、全開始済Taskの観測後に、信頼された同device世代のGraphicsDeviceRetirementProofを得られた場合だけbatch.RecoverAsync(proof)を呼ぶ。RecoverはGPU側の隔離を回収するが、surface releaseの証明を捏造せずsurface pinを残す。その後WaitForSurfaceReleaseAsync→RetireAsync→surface.Disposeへ進む。native surfaceも失われreleaseを証明できない場合は当該native lifetimeを保証する退役確認が得られるまで保持し、通常のAbort・再Submit・Reconfigureで回避しない。
- **終了との対応**: 全slotの上記回収後にsession.DrainAsyncで残る部分frame/epochを回収し、独立export/useが返ったことを確認してtemplate、session.RetireAsync、swapchain/surface/device、runtime停止の順へ進む。停止中の配送も同じpumpで待ち、失敗したownerを外側finallyでDisposeしない。

- **再試行可能性**: sessionはbatchと部分prepareを、hostはsurfaceとsemaphoreを常に到達可能な台帳へ保持する。表示中の使用leaseはhostがWaitForSurfaceReleaseAsyncでsurface releaseを確認するまでpinし、session.DrainAsyncがGPU完了側を回収してもこのpinを失わない。回収再試行で成功済解放を繰り返さず、主例外とcleanup失敗を別保存する。Runtime停止Task中も必要なHost lifecycle/cleanup pumpを継続する。simulationやイベント処理の例外も同じ停止・回収へ入り、外側finallyで強制Disposeしない。証明のない有限時間解放は保証しない。

batchは送信試行前に全ticketを隔離し、次の状態で回収方法を選ぶ。surface pinの返却はGPU側状態と独立である。

| batchの状態 | 遷移の根拠とDrainOrAbortAsync |
| --- | --- |
| NotAttempted | Queue未試行。開始taskをdrainしてAbortし、登録済surface pinはrelease確認まで残す。 |
| AcceptanceUnknown | Queue呼出し前にこの状態へ移る。例外でreceiptなしなら保持して拒否。trusted device proofのRecoverだけがRecoveredへ進める。 |
| KnownSubmitted | 実receiptをattach前に保存。attach失敗でも既知。receiptの実GPU完了まで待ちGpuCompleteへ進む。 |
| GpuComplete / Recovered | command-firstのGPU側回収を再試行。成功済返却はskip。native surface releaseを捏造しない。 |

### 共通planとhostの責務

通常pipelineの呼出し側はCompileが返すCoreのCompiledPipelinePlanにPrepareAsync、ExecuteAsyncを順に呼ぶ。PrepareではCPU評価・Submit・Presentを行わず、Executeが実処理・実送信・必要な実完了待機を所有する。GPU固有実行クラスはinternalとし、hostはCreateExecutionやcastを行わない。共同表示は閉じたbatchの共通planと内部coordinatorを使い、個別Executeをawaitしてから未送信batchをSubmitする循環を作らない。本書のraw native送信・receipt・surface手順は明示interop escapeであり、通常pipelineの第二executorではない。Present、surface release、固定owner pumpはapplicationが所有する。

## 検討した代替案

- 全turnを描画完了まで同期停止する: 制御は単純だが、イベントと固定owner配送を止めるため選ばない。有限slotと継続pumpを使う。

## 結果と影響

有限slotへ取得image・semaphore・batch・開始済Taskを保持し、coordinatorがturnを進めながらowner phaseをpumpする。Submit受理直後にPresentし、実GPU完了とsurface releaseを確認してからslotを返す。

- **loopの受入条件**: 一slot満杯時もイベント/simulation/pumpが進み、仕事数が有限である。zero-size、取得全結果、resize、PresentLost、送信前後の失敗、取消し、shutdownで開始済Taskをdrainし、GPU完了とsurface releaseを別に確認する。PresentをCPU GPU待機より先に行い、影響しない世代を止めない。
