# ADR-GRAPHICS-0053: 直接commandと構造化frameを同じ送信台帳で結合する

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

変更後は同じcommandをmanifest付きsegmentとして登録し、Graphと2Dの処理も同じbatchへ加える。batch自体はsessionが失敗時も保持する。

### 直接command bufferと共通計画の共存

GraphicsFrameScopeはsurfaceを持たない一回限りのGPU仕事scopeとし、表示アプリの共同送信hostが有限個のsegmentを同じ台帳へ登録して送信する。

- **二種類の記録**: RenderGraph・2D・画像効果・typed Graphicsは共通IRへstructuredに展開する。直接command bufferを使うsystemは実際のIGraphicsCommandBufferへ記録でき、その算法をStageやRenderGraphへ書き換える必要はない。直接記録はIR内の不透明な旧Graph.Run nodeではなく、別のfinished bufferを持つ明示interop segmentである。
- **共同host**: アプリがGraphicsSubmissionBatchを組み立て、surface acquire、segment順、共有資源のversionと状態、実Submitとreceipt、Present、GPU完了、surface release、退役を統括する。batchはsessionの同じidentity・予算・回収台帳を使う制限境界であり、第二のallocatorやcomponent別送信器ではない。
- **有限manifest**: 直接systemはrecord前に実command identity、device世代、全資源の正規化identity・subresource範囲、read/write、入力と出力version、initialized、entry/exitのstage/access/layout、参照closure、独立使用lease、準備物のownerを申告する。shader-dataの推移的参照、whole-table物理露出、attachment、copy、vertex/index、indirectもclosureへ含める。内部barrierは直接作者の責務、segment間barrierは共同hostだけの責務とし、同じ遷移を双方が挿入しない。
- **検査**: batchは別名をphysical allocation identityへ正規化し、closure不足、未知状態、未保持参照、別世代・別command向け準備、未申告write、重複所有、上限超過を記録前に拒否する。未知callbackを安全認定しない。native作者の完全申告は契約であり、任意nativeコードのGPU挙動を静的証明するsandboxではない。
- **状態と順序**: 全manifestとstructured宣言のimport/exportを先に固定し、全体のRAW/WAR/WAW、旧version保持、entry/exit状態を一度だけ解決してからbound recordへ入る。同queue順序だけでメモリbarrierが不要とはしない。境界barrierはhost所有のbridge bufferへ記録し、実command列の一部に含める。cross-queueは明示syncと所有移管が必要であり、本節の単一queue batchでは拒否する。
- **外部との授受**: 資源はexport/acquire leaseで渡す。leaseには内容version・producer依存・状態・範囲・世代と保持責任を含める。未送信の予約からqueued/in-flight、command退役までalias再利用・破棄を禁止する。外部allocationは借用し、allocation ownerを二重移管しない。共通管理componentの独立allocator/table禁止は継続するが、直接systemが既に所有するnative資源・tableの使用leaseを検証して受け入れることは禁止しない。

~~~text
raw scene ── finished CB A ─┐
                          │ entry/exit・version・closureを共同台帳へ登録
Graph postprocess → 2D UI ─┼─ structured IR → Compile/Prepare → finished CB B
raw debug overlay ─ CB C ─┘
    → A → bridge → B → bridge → C → Present状態へのbridge
    → Queue.Submit(全buffer, acquire wait, render-done signal) 一回
    → receiptを全segmentへ一度だけ接続 → surface.Present(render-done)
    → GPU完了 と surface release → command-first退役
~~~

record-only経路はCompile/Executeと同じ一回限りの権利を消費し、送信せずに共同hostへ所有ticketを渡す。

- **RecordForSubmissionAsync**: Sealによる全体Compileを経て、当該segmentのPrepare・Record・Finishを行い、finished buffer列と解放可能なownership ticketを持つPreparedSubmissionSegmentを返す。Submit・Present・CPUのGPU完了待機を行わない。失敗・取消しでも再実行できず、部分ownerはsession台帳に残す。
- **計画の順序**: batch.SealAsyncは最初のawaitより前に全structured frameを同じatomic one-shot権利で予約し、全manifestと初期状態を検証して全体compileと境界解決を完了する。以後のRecordForSubmissionAsyncはその予約の唯一の継続であり、二回目のclaimではない。単独CompileAsyncやExecuteAsyncとの競合はSeal段階で拒否する。RecordForSubmissionAsyncが先に呼ばれた場合も同じSeal/claimを行い、予約済batchでは高々一回のrecord継続だけを認める。準備開始後にmanifestやversionを追加しない。
- **送信試行前の移行**: batch.Submitは正確な順序付きcommand列、expected segment coverage、device/queue/epochを検証し、全参加ticketを原子的にsubmit-attempted/quarantineへ移してから実Queue.Submitを呼ぶ。例外で受理が不明でも全ownerを保持する。戻り後のAttachだけを安全境界にしない。
- **receipt**: 一回の実Queue.Submit成功で得たIGraphicsSubmissionはbatchだけが所有する。batchはQueue受理で得た実receiptを内部attachより先に自身の台帳へ保存してKnownSubmittedへ移す。attachが例外になってもreceiptと正確なcoverageを失わない。内部attachは全対象ticketへ一度だけ行い、subset・別buffer・二重attach・同ticketの再送信を拒否する。segmentはreceiptの借用参照だけを持ち、IGraphicsSubmissionを個別Disposeしない。submit前に全attach予約を済ませ、受理後の接続失敗でもbatchからownerを失わない。
- **退役**: 実submissionと全commandの完了後（表示imageの使用leaseはhostがsurface releaseも確認した後）、全segmentとbridgeのcommandを先に退役し、共有submission handleを一回解放してからprepared/table/view/allocation/import/frameの順で返す。exportが残れば必要ownerを保持する。未送信ticketはAbortAsyncで安全に返せるが、送信試行後は実完了または信頼されたdevice世代退役証明まで返さない。cleanup失敗は同台帳で再試行する。
- **単独経路**: offscreenのframe.ExecuteAsyncも同じsegment/ticket/receipt内部機構を使い、必要epochごとのSubmit・Waitと最後の退役まで行う。複数epochでもframeのclaimは一回であり、公開RecordForSubmissionAsyncを同frameへ繰り返し呼ばない。surface acquireやPresentは所有しない。同frameでExecuteと共同送信を混在させない。
- **複数epochの範囲**: 本節の共同batchとRecordForSubmissionAsyncは単一GPU epochだけを受け入れ、GPU→Download→CPU→Upload→GPUを含むframeは送信・記録前に拒否する。複数epoch契約を一回Submitへ圧縮しない。その仕事は別のoffscreen frameの単独実行で各epochを完了し、明示export leaseを保持して、新しい単一区間の表示frameへimportする。各frameのclaimは高々一回である。準備という名前のメソッドに隠れたSubmitを入れない。独立exportが必要なoffscreen仕事は、実行前にsourceFrame.ReserveImageExport(output)で保持を予約し、Execute成功後だけAcquireUseする。AcquireImage(use)成功時に既知identity/range/state/versionと使用権をbatchへ一回移管し、失敗時はcallerが保持する。予約を返しても独立useのpinは残り、consumer command退役と最後のuse返却までsource資源を回収しない。Executeの完了だけでは未予約出力の保持権を取得しない。

次は取得済みの同じtargetをraw scene→Graph postprocess→2D UI→raw overlayの順に使う変更後の例である。directSourcesは後述の公開DirectSegmentSource契約でmanifestと実記録能力を渡すアプリの二systemである。Scene(target)とOverlay(uiOutput)は必要なtarget viewを解決し、native資源とcommand-local準備を完了してからsourceを返す。これらは宣言・準備だけを行い、送信・GPU待機をしない。

~~~csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.RenderGraph;
using Lumyte.Graphics.Drawing2D;

// hostが保持するacquiredを借用する。失敗時もbatchはsessionに残る。
async Task PrepareMixedAsync(GraphicsSubmissionBatch batch, IGraphicsSurfaceFrame acquired,
    DrawingSceneSnapshot2D uiSnapshot, Action onSurfaceRegistered, CancellationToken ct)
{
    InteropImageLease target = null!;
    DirectSegmentSource sceneSource = null!;
    await graphicsOwner.InvokeAsync(() =>
    {
        target = batch.AcquireSurfaceImage(acquired);
        onSurfaceRegistered(); // アプリのno-throw代入。成功登録直後、次の失敗点より前。
        sceneSource = directSources.Scene(target); // 実command-local準備も固定owner上。
    });
    DirectSegmentHandle scene = batch.AddDirect(sceneSource);
    InteropImageVersion sceneOutput = batch.Output(scene, target);

    var frame = session.CreateFrame();
    var graph = frame.AsRenderGraph();
    PlanImage sceneImage = graph.ImportImage(sceneOutput);
    PlanImage post = graph.AppendEffect(postEffect, sceneImage);
    PlanImage composed = graph.CopyTo(post, sceneOutput); // 同targetの新versionを作る。
    var contexts = new GraphicsContextFactory(frame);
    batch.Own(contexts); // 同じ回収台帳への一回の移管。
    DrawingInputBuffers2D uiInputs = DrawingInputs2D.FromSnapshot(frame, uiSnapshot);
    PlanImage withUi = renderer.DeclareOnto(frame, uiInputs, contexts, composed);
    InteropImageVersion uiOutput = batch.AddFrame(frame, withUi);
    DirectSegmentSource overlaySource = null!;
    await graphicsOwner.InvokeAsync(() => overlaySource = directSources.Overlay(uiOutput));
    DirectSegmentHandle overlay = batch.AddDirect(overlaySource);
    batch.ExportForPresent(batch.Output(overlay, target));

    await batch.SealAsync(ct); // 全manifest・importの実初期状態→全体compile→順序とbarrier。
    PreparedSubmissionSegment a = await batch.RecordDirectAsync(scene, ct);
    PreparedSubmissionSegment b = await frame.RecordForSubmissionAsync(batch, ct);
    PreparedSubmissionSegment c = await batch.RecordDirectAsync(overlay, ct);
    // ここまではSubmitなし。別finished bufferとticket。共同hostがこのbatchを明示送信する。
}
~~~

- **準備と使用**: AddDirectのsourceは未記録の実commandを含む。Seal後、RecordDirectAsyncは固定owner上でそのcommandを渡して同期recordし、Finishする。command-local準備は記録前に完了し、callback中の追加allocation/table登録を認めない。structuredのnative準備も同じcompile済みclosureを使う。
- **入力状態**: AcquireSurfaceImageはbackendから実際の取得image identityと初期state/accessを受け取り、独立した使用leaseを発行する。初回Undefinedか再利用Presentかをアプリが推測しない。hostは元のIGraphicsSurfaceFrameを保持し、使用lease返却だけでsurfaceを解放しない。一般importにもinitialized/content versionとincoming access scopeを必須とし、layoutだけのimportでraw producerのwrite依存を失わない。
- **同targetの書込み**: CopyToとDeclareOntoは前versionを読み必要範囲をpreserveし、新versionを返す。2DのLoad/painter/backdrop規則を維持し、UIだけtargetをclearし直さない。raw overlayもuiOutputをpreserveするmanifestを持つ。
- **private出力の構成**: 各systemが別offscreen出力を作り、export/importして最後に合成する構成も選べる。同じidentity/version/使用leaseを渡し、独立snapshotと偽らない。同batch内のinterop versionは未完了producerの依存を伝える宣言handleであり、GPU完了・退役後にValueを公開する独立export leaseとは区別する。旧version保存のcopy・非alias配置は共通台帳が一度だけ決定する。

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
// recordAが更新し、recordBがその頂点を描く。Seal/Record/Submitは上記と同じ。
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

### 契約と API 差分

以下は固定基準コミットに対する提案宣言であり、基準実装の機能とは扱わない。既存wire ABIと借用allocationの所有権は維持し、呼出し側も新しい宣言・所有契約へ移行する。

~~~diff
 namespace Lumyte.Graphics.Abstractions
 {
+    // 同device世代の同allocationは型付き別名を含め同じ値。defaultは無効。
+    public readonly struct GraphicsAllocationIdentity;
+    public interface IGraphicsResourceIdentitySource
+    {
+        public GraphicsAllocationIdentity AllocationIdentity { get; }
+    }
-    public interface IGraphicsTexture : IDisposable
+    public interface IGraphicsTexture : IDisposable, IGraphicsResourceIdentitySource
     { /* 既存メンバーは維持。viewはTextureのidentityとInfoのrangeを使う。 */ }
-    public interface IGraphicsBuffer<T> : IDisposable where T : unmanaged
+    public interface IGraphicsBuffer<T> : IDisposable, IGraphicsResourceIdentitySource where T : unmanaged
     { /* 既存メンバーは維持。 */ }
-    public interface IGraphicsShaderDataBuffer<T> : IDisposable where T : struct, IShaderArguments
+    public interface IGraphicsShaderDataBuffer<T> : IDisposable, IGraphicsResourceIdentitySource
+        where T : struct, IShaderArguments
     {
+        // 既存メンバーは維持。同allocation wrapperは同identityを公開。
+        // 元bufferの型を保つ。static wire契約不一致は書込前に拒否する。
+        // sourceは同期的に消費し、mapped Upload以外を拒否。未対応実装は明示失敗。
+        void CopyFrom<TSource>(ReadOnlySpan<TSource> source, ulong elementOffset = 0)
+            where TSource : struct, IShaderArguments;
     }
+    public readonly record struct SurfaceImageEntryState(TextureState Layout,
+        BarrierScope Access, bool Initialized, ulong ContentVersion);
     public interface IGraphicsSurfaceFrame : IDisposable
     {
+        // 取得成功時の実状態。acquire同期を不要にする値ではない。
+        // 初回Undefined/再利用Presentをbackendが区別。未知状態ではinteropを拒否。
+        public SurfaceImageEntryState EntryState { get; }
     }
 }
 namespace Lumyte.Graphics.Planning
 {
+    public readonly record struct InteropState(BarrierScope Access,
+        TextureState? Layout, bool Initialized);
+    // buffer byte range、texture aspect/mip/layerを区別する有限範囲。
+    public readonly struct InteropSubresources;
+    public abstract class InteropResourceLease
+    {
+        public GraphicsAllocationIdentity Identity { get; }
+        public InteropSubresources Range { get; }
+        public InteropState InitialState { get; }
+        public InteropResourceVersion InitialVersion { get; }
+    }
+    public sealed class InteropImageLease : InteropResourceLease
+    {
+        // 借用view。raw作者はこれを使い実command-local準備を行える。
+        public IGraphicsTextureView View { get; }
+        public new InteropImageVersion InitialVersion { get; }
+    }
+    public sealed class InteropBufferLease<T> : InteropResourceLease where T : unmanaged
+    {
+        public new InteropBufferVersion<T> InitialVersion { get; }
+        public uint ElementStride { get; }
+    }
+    public sealed class InteropBufferVersion<T> : InteropResourceVersion where T : unmanaged
+    { public new InteropBufferLease<T> Resource { get; } }
+    // 未完了producer依存を含む宣言handle。CPU内容やallocation ownerではない。
+    public abstract class InteropResourceVersion
+    {
+        public InteropResourceLease Resource { get; }
+    }
+    public sealed class InteropImageVersion : InteropResourceVersion
+    { public new InteropImageLease Resource { get; } }
+    public enum InteropAccess { Read, WriteDiscard, ReadWrite }
+    // writeはAddDirect時に後継versionを生成。ReadWriteはinitialized入力必須。
+    public sealed record DirectResourceUse(InteropResourceVersion Input,
+        InteropSubresources Range, InteropAccess Access,
+        InteropState Entry, InteropState Exit);
+    public sealed record DirectSegmentSource
+    {
+        // 未記録・同device。AddDirect成功時に実command所有権を一回移管。
+        public required IGraphicsCommandBuffer Commands { get; init; }
+        public required IReadOnlyList<DirectResourceUse> Uses { get; init; }
+        // 不変・有限。推移参照/whole-table等の物理closureも含む。
+        public required IReadOnlyList<InteropResourceLease> ResourceClosure { get; init; }
+        // 独立使用lease/準備ownerだけを移管。allocation自体は借用。
+        public required IReadOnlyList<IDisposable> UseOwners { get; init; }
+        // 上記実commandへ同期記録。Finishはbatchが行う。完全申告は作者契約。
+        // 未申告参照、allocation/table追加、Submitは禁止。
+        public required Action<IGraphicsCommandBuffer> Record { get; init; }
+    }
+    // batchが発行。default/foreign/staleを拒否。
+    public readonly struct DirectSegmentHandle;
+    public sealed class PreparedSubmissionSegment
+    {
+        public IReadOnlyList<IGraphicsCommandBuffer> CommandBuffers { get; }
+        public SubmissionOwnershipTicket Ownership { get; }
+    }
+    // 実command集合/世代/epoch/producerへ束縛された回収entry。独立Dispose不可。
+    public sealed class SubmissionOwnershipTicket;
+    // 構築不可。実IGraphicsSubmissionはbatchだけが所有する借用view。
+    public sealed class GraphicsSubmissionReceipt
+    {
+        public IReadOnlyList<SubmissionOwnershipTicket> ExpectedCoverage { get; }
+        public IReadOnlyList<IGraphicsCommandBuffer> ActualCommands { get; }
+    }
+    public enum GraphicsBatchSubmissionState { NotAttempted, AcceptanceUnknown, KnownSubmitted, GpuComplete, Recovered }
+    public sealed record GraphicsBatchRecoverySnapshot(
+        GraphicsBatchSubmissionState Submission, bool SurfacePinsOutstanding, bool CleanupPending);
+    public sealed class GraphicsSubmissionBatch
+    {
+        // 固定owner上で実初期state/access/identityをbackendから取得。
+        // turn寿命表示は入場前に拒否。
+        // 元surfaceはhost所有。使用lease返却はsurface releaseではない。
+        // hostのsurface pinをrelease確認まで残し、session drainだけでは返さない。
+        // 登録/pinの公開は成功時だけ。失敗時はsurface未登録のままで、
+        // 内部の部分ownerだけをsessionが回収する。hostは元surfaceを保持する。
+        public InteropImageLease AcquireSurfaceImage(IGraphicsSurfaceFrame surface);
+        // 使用権を一回移管しbackend identityへ正規化。既知incoming状態必須。
+        // export useではValueのview/description/state/versionとの一致も検証。
+        public InteropImageLease AcquireImage(IGraphicsTextureView view,
+            IDisposable independentUseLease, ImageDescription description,
+            InteropState incoming, ulong contentVersion);
+        // use.Valueのview/description/state/version/identity/rangeをそのまま継承。
+        // 検証成功時だけ使用権を移管。失敗時はcallerがuseを保持。
+        public InteropImageLease AcquireImage(GraphicsImageExportUseLease use);
+        public InteropBufferLease<T> AcquireBuffer<T>(IGraphicsBuffer<T> buffer,
+            IDisposable independentUseLease, InteropSubresources range,
+            InteropState incoming, ulong contentVersion) where T : unmanaged;
+        public DirectSegmentHandle AddDirect(DirectSegmentSource source);
+        public InteropImageVersion Output(DirectSegmentHandle segment, InteropImageLease image);
+        // 同batch/世代・physical identity/subrange/element type/stride/version、writerとcoverageを照合。
+        // read-only segment、foreign/stale output、未宣言/未初期化範囲はRecord前に拒否。
+        public InteropBufferVersion<T> Output<T>(DirectSegmentHandle segment,
+            InteropBufferLease<T> buffer) where T : unmanaged;
+        // 宣言済frameのoutputを同batchの未完了producerとして公開。
+        public InteropImageVersion AddFrame(GraphicsFrameScope frame, PlanImage output);
+        // 同一取得imageの最終versionだけ。Present状態へのbarrier/rootを追加。
+        public void ExportForPresent(InteropImageVersion output);
+        public void Own(IDisposable useOwner);
+        // 最初のawait前に全frameをatomic claim/freeze。単一epochだけ。
+        // 全manifest→共通compile→境界barrier。Submit/Presentなし。
+        public ValueTask SealAsync(CancellationToken cancellationToken = default);
+        public ValueTask<PreparedSubmissionSegment> RecordDirectAsync(
+            DirectSegmentHandle segment, CancellationToken cancellationToken = default);
+        // 全segment ready後だけ公開。bridgeを含み順序と実command identityを固定。
+        public IReadOnlyList<IGraphicsCommandBuffer> CommandBuffers { get; }
+        public PipelineStage AcquireWaitStages { get; }
+        // 固定owner。全ticketを先に隔離→実Queue.Submit一回→receipt一回attach。
+        // exact commands/coverage/waits/signalsを検証。再Submit禁止。
+        public GraphicsSubmissionReceipt Submit(QueueSubmitDesc description);
+        // 取消しは待機だけ。surface releaseを含まない。
+        public ValueTask WaitForCompletionAsync(CancellationToken cancellationToken = default);
+        // hostが明示呼出し。登録済surfaceだけに既存WaitForReleaseAsyncを配送し、
+        // 完了を記録してsurface pinを返す。Submit/Present/GPU waitはしない。
+        // 取消し時はpinを維持。未送信acquireのreleaseにも同じ境界を使う。
+        public ValueTask WaitForSurfaceReleaseAsync(IGraphicsSurfaceFrame surface,
+            CancellationToken cancellationToken = default);
+        // 診断用snapshot。判定と回収の正本はbatch内台帳。
+        public GraphicsBatchRecoverySnapshot RecoveryState { get; }
+        // 全開始taskをdrain。未試行ならAbort、既知receiptなら実完了を待つ。
+        // unknownは証明なしで拒否。surface pin/native releaseは別操作で残す。
+        // 成功済cleanupをskipし、失敗時も同じowner集合から再試行できる。
+        public ValueTask DrainOrAbortAsync(CancellationToken cancellationToken = default);
+        // 未送信仕事だけ。開始済prepareを全drainしてcommand-first回収。
+        public ValueTask AbortAsync();
+        // GPU完了と必要surface pin返却後、またはAbortの回収再試行。
+        // 使用中/受理不明は拒否。独立exportが残るownerも保持。
+        public ValueTask RetireAsync();
+        // 同device世代のGPU側回収だけ。surface pinは別のrelease確認まで残す。
+        public ValueTask RecoverAsync(GraphicsDeviceRetirementProof proof);
+    }
 }
~~~

- **所有の一意性**: AcquireImage/AcquireBufferの使用権は共通ledgerへ一回移す。frameのimportは制限viewを借り、同じIDisposableをframeとbatchへ別々にOwnしない。DirectSegmentSource採用失敗時は呼出し側がownerを保ち、成功後はbatchだけが回収する。frame作成直後の失敗もsessionが保持する。
- **manifestと実記録**: DirectResourceUseは入力versionと境界状態を記述し、AddDirectがwriteの後継versionを一度だけ発行する。Outputはその登録結果だけを返す。entryへの遷移はbridgeが行い、raw recordはentryから開始してexitを満たす。準備済tableの全参照と実commandへの束縛はSeal前に検証し、宣言不能なら記録を始めない。

## 検討した代替案

- 直接systemも全てStageへ書き換える: structured解析を統一できるが、実commandの独自記録能力と正常な外部interopを失う。有限manifestを持つ別segmentと共同hostを選ぶ。

## 結果と影響

有限manifestを持つ直接segmentと構造化frameを同じbatchへ登録し、全体の依存と境界barrierを解決してから記録する。実Submitの正確なcoverageとreceiptをbatchが一度だけ所有し、GPU完了とsurface releaseを分離して回収する。

- **共同送信の受入条件**: raw scene→Graph postprocess→2D UI→raw overlayで同じ取得targetの内容を継承し、正確な全command列を一回のQueueSubmitDescで送る。別名/subresourceのRAW/WAR/WAW、incoming access、initialized/version、境界barrierと旧version保持を検証し、shared owner・予約・allocatorを二重化しない。
- **ticketの受入条件**: 実Submit前の全参加者隔離、受理不明、attach途中失敗、wrong/subset command、coverage不足、二重attach/Submit、同frameのCompile/Execute/record競合を検証する。複数bufferのreceiptを一つだけ所有し、command-first退役とcleanup再試行でもsubmissionを二重Disposeしない。
- **二入力とbufferの受入条件**: Compositeを単項Thenへ接続できず、Graphのsource/backdrop必須二入力を照合する。Aが書いたtyped buffer versionをBが読み、read-only/foreign/stale/writer不一致をRecord前に拒否する。
- **回収状態の受入条件**: Queue受理後attach失敗でもbatchがreceiptを保持してKnownSubmittedと判定する。未試行Abort、unknown trusted proof、既知receipt実完了、surface release独立、成功済cleanupのskipと再試行を確認する。
- **境界の受入条件**: 不完全なraw closure、未知state、未保持参照、別command向けnative準備をrecord前に拒否する。directの任意GPU挙動を静的に証明したとは扱わない。複数epochの共同batchとturn寿命のBrowser表示を入場前に拒否し、offscreen複数epoch→明示export/importの別frame表示を検証する。cross-queueを同queue順序で代用しない。
