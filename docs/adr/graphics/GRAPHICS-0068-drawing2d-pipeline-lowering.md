# ADR-GRAPHICS-0068: 2Dコマンド列を型付きPipelineへ変換する

- 状態: 採用
- 日付: 2026-11-29
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`
- 変更関係: 一部変更
- 変更元: [GRAPHICS-0018](GRAPHICS-0018-2d-graphics-engine.md#決定)の命令別interface・準備と所有、[GRAPHICS-0022](GRAPHICS-0022-2d-render-graph-layers.md#決定)の親Graph接続。
- 変更対象: CPU入力の正規化、decoder選択、有界展開、元順の結果とbatchの公開。
- 継続する判断: 不変CPU記録、painter順、sample/paint/clip、layer/effect/opacityと背景置換、完了までの保持。

## 背景

2D算法を組み替える作者は、記録command型ごとの配送とGPU準備を分離しながら、異種commandをまとめたgeometry・coverage・paint処理を構成したい。基準コミットの src/Graphics/Lumyte.Graphics.Drawing2D/Execution/Renderer2D.cs とDrawingCommandRenderers2D.cs は11種類のtyped slotを持つが、任意typed IRへの公開decoder Pipelineと記録単位のoverrideは持たない。

## 決定

CPUコマンド列と補助arena・opaque資源directoryを一つのDrawing Pipelineへ入力し、内部で検証・選択・任意typed IRへのdecode・元順の合流を行う。command型は記録schemaであって最適化境界ではなく、同じ選択decoderの担当集合を一回のStageへ渡す。

### 利用者の変更前・変更後

効果と2Dを画像の意味が見える宣言へ展開し、同じLowerと共通準備を使用する。

- **基準の効果**: src/Graphics/Lumyte.Graphics.ImageEffects/ImageEffectDefinition.cs のAppendPassesからEffectGpuPass.Appendを通して親Graphへ一時画像とpassを追加する。
- **基準の2D**: src/Graphics/Lumyte.Graphics.Drawing2D.RenderGraph/Drawing2DRenderGraphExtensions.cs のAppend2DがRenderGraphRenderer2Dへ渡し、batch/layer/effectを親Graphへ追加する。元からnested Graphを別compile/executeする方式ではない。
- **変える点**: 親Graphへ載せること自体ではなく、component別の準備・引数table・ownerを共通IR/Prepare/退役へ集約する。
- **効果の展開**: ぼかしなら解析したhaloと必要入力ROIを保持して、水平pass→中間version→垂直pass→出力versionをLowerする。Tintなら共通のTintEffect.Lower一つを使い、Graph入口とPipeline入口で別の実装を書かない。
- **2Dの展開**: 不変描画記録からpainter順、clip、layer、背景snapshot、effect、opacity、合成を取り出し、選択した型付き算法を同じframeへ展開する。

変更前は2Dが返す準備ownerも、親GraphのGPU完了まで利用者が保持する。

~~~csharp
using Lumyte.Graphics.Drawing2D.RenderGraph;

using PreparedDrawingPasses2D drawing = await parent.Append2D(renderer, ct);
// parent全体のCompile/Record/Submit/Waitは一回だけ。
// drawingはGPU完了とplan解放まで保持する。
~~~

変更後は、command種類ごとの型付き既定経路と、同じ種類の個々の記録への明示overrideを、Pipeline内部のSelectRoutesStageが不変の経路登録表から選ぶ。

- **比較元**: 基準コミットの src/Graphics/Lumyte.Graphics.Drawing2D/Execution/DrawingCommandRenderers2D.cs はFillRect、FillRoundedRect、FillCircle、DrawLine、FillPath、StrokePath、DrawImage、DrawCoverageMask、DrawDistanceField、DrawMesh、DrawPaintGraphの11個の型付きslotを持つ。種類別選択は既存であり、追加するのはtyped Pipeline templateへの接続と記録単位のoverrideである。
- **記録の型**: 同コミットの src/Graphics/Lumyte.Graphics.Drawing2D/Model/DrawingCommand2D.cs はcaptured Stateを持つ不変record、同ディレクトリのFillRectCommand2D.cs はRect・Paint・Stateを持つsealed recordである。geometryだけへ落としてPaintやclipを失わない。

変更後の主例は「2Dコマンド別の経路と再利用」のRegisterDecoderからRenderer2D.Declareまでである。入力全体のtemplateを一度Buildし、同じframeへ宣言する。

### 2D入力とPipeline内の分岐・再利用

入力adapterは描画記録を型付きバッファ束へ写し、一つの再利用可能なDrawing Pipelineが内部の構造解析・route分岐・安定合流を所有する。

#### 2D入力バッファと構造解析

2DはCPU描画コマンド列と補助バッファの型付き束を一つのDrawing Pipelineへ入力し、その内部で検証・分岐・合流する。ここでのコマンド列は不変のCPU記録であり、nativeの`IGraphicsCommandBuffer`ではない。

- **入力adapter**: CanvasのDrawList2D、DrawingSnapshot2D、DrawingSceneReadLease2DからDrawingInputBuffers2Dを作る。adapterは記録とretained placementをcanonicalな型付きviewへ写すだけで、geometry計算・route選択・GPU準備を行わない。後段StageがHost/Deviceの配置とUpload/Downloadを明示選択し、全バッファを一括で暗黙uploadする契約にはしない。
- **sourceとの対応**: 基準コミットの src/Graphics/Lumyte.Graphics.Drawing2D/Model/DrawList2D.cs は11種類のtyped command配列と_typeOffsets、painter順の記録を持つ。同ディレクトリのFillPathCommand2D.csはPath/Paint/State、DrawMeshCommand2D.csとMesh2D.csは頂点・index・coverageを保持する。Retained/DrawingSceneEntry2D.csはcontent、transform、clips、content/property revisionを持ち、DrawingSnapshot2D.csとDrawingSceneReadLease2D.csはentryとresource使用権を保持する。これらの意味を入力schemaへ移し、準備済GPU payloadをCPU入力と混同しない。Rendering/DrawRecord2D.csとDrawRecordPage2D.csのRecords/Paints/Clips/Numeric/Images/Masksは後段のGPU用lower結果であり、入力schemaの必須wire配置にはしない。
- **主バッファ**: Commandsは元のordinal、command type、typed payloadのoffset/count、route keyまたはdefault指定、scope/placement indexを持つpainter-order tapeである。Payloadsは種類別の`DrawingCommandPayload2D<TCommand>`を保持し、TCommandは既存command型を識別する型引数として使う。image等を持つ旧recordをそのままCPU可読payloadへ包まず、GPU参照をresource indexへ置換する。
- **native参照の正規化**: adapterはDrawImageCommand2D.Imageのviewとsampler、DrawCoverageMaskCommand2D.Mask、DrawDistanceFieldCommand2D.Field、および全commandのpaint DAG中のImagePaintNode2D/ImagePattern2Dを推移的に走査する。Composite/Layers/Transform/Opacity/Clip paintの子、meshのPaint、layer/mask/clipの画像参照も同じ規則で展開し、native view/sampler/ownerをCPU payloadへ残さない。基準のgeometric clipとMesh2D自体は数値/geometry indexへ写す。画像を伴う拡張clip/mask/meshも明示schemaとopaque資源列挙を必須とする。CPU側にはsource rect、alpha、tile/filter、変換等の数値とrole付きresource indexを残す。ImagePattern2Dはnative samplerを持たないためfilter/tileは数値metadataとし、必要なsampler recipeを共通計画で宣言する。Image2D等のnative samplerはopaque表の独立使用leaseへ分離し、画像とsamplerのindexを区別する。生TCommand、Image2D、ImagePattern2D、PaintNode2Dへの隠れた参照をCPU viewに保存しない。
- **補助バッファ**: Geometry（path verb/point、mesh vertex/coverage/index）、Paint（paint DAG、stop、parameterとresource index）、State（transform、clip ancestry、save/restore・layer boundary、opacity/effect）、Placements（retained entry、content/property revisionと全体ordinal写像）を別arenaとして保持する。schemaごとにoffset/countの単位、index先、strideとversionを固定し、typed sliceを跨ぐ参照も検証する。geometry/paint/clipの意味をadapterで解決せず、作者Stageへ必要なviewを渡す。
- **canonical CPU schema**: arenaは不変object-backed viewでもpacked CPU wireでもよい。どちらも型・数値配置・有限extentと参照indexを固定し、packed形式はlittle endianと明示alignment/strideを持つ。CPU schemaはshader ABIやnative pointerではなく、flat packingを必須にしない。未使用rangeはoffset=0/count=0とし、使用rangeはchecked(offset + count)、packed形式のchecked(count * stride)と全体bounds、alignment、schema/type/version、参照先index、ordinalの一意性・対応を検証する。overflow、foreign generation、未知schema/version、type不一致、壊れたscope、未使用rangeの非zero値を部分宣言前に拒否する。空command列も構造検証を通し、DeclareOntoではtargetを保持する。
- **CPU projectionの正本**: Stage作者はcpu.FillRect(span)やcpu.DrawImage(span)でRect、Paint、State、SourceImage、Sampler、SourceRect、DestinationRectを名前で読む。adapterは読む前に同じ入力generationとtape entry、command型を検証する。拡張作者はpublic typed codecとtokenを登録して同じPayload(span, token)を使う。低水準generic payloadは診断用に限定し、named viewとtyped tokenを同じcanonical projectionへ接続する。spanのinput generation、元ordinalと登録済tape entryの一致、command型、payloadのschema/versionとrangeを検証し、object-backedなら不変payload view、packedなら登録済schemaのdecoderから同じ型付きCPU payloadを返す。decode前に保持bytesと作業量を予約し、作者adapterもこのprojection入口を使う。unmanaged限定のarena.Readはgeometry等の数値列専用であり、参照型payloadの取得やGPU資源lookupに使わない。Metadata projection stageもこの入口から得たpayloadと同generationのCpuViewsだけを公開する。
- **GPU参照**: Drawing frontendはDeclareのadmission前に同context factoryへDrawingResourceDirectoryValidator2D.Registerを行い、templateに固定したdrawingLimits.Resourcesと一致させる。登録済Graphics authorityはDrawingResourceInputs2Dの全entryを専用directoryとして検証する。一般bundleの深さ16・子総数64は維持し、scene画像数をその子数へ平坦展開しない。ただし未走査リストをhandleで隠す例外にはしない。DrawingResourceInputs2Dは別のopaque bundleであり、全texture/imageとsamplerのimport済宣言子と独立使用leaseを同frameのimport ledger authorityへ接続する。device世代、frame、内容version、producer、range/状態をadmissionで照合する。CPU側resource indexはこの表の範囲だけを指す。bundleはdirectory tokenを列挙し、authorized validatorが内部の全opaque entryを走査する。DrawingInputBuffers2D全体やGPU参照をICpuPipelineValueと偽装しない。CPU Stageには検証済の数値metadataだけをprojectionする。
- **GPU lookupの正本**: Paint作者はDrawing接続assemblyのDrawingResourceLookup2D.Image/Samplerへrole付き参照を渡す。lookupは、Graphics能力と当該invocationのresources/metadataの両入力leaseを受け、payloadの整数resource indexからImageSchemaのPlanImage、またはsampler roleのPlanSampler宣言を返す。index bounds、command schema上の資源roleと期待schema、metadataのinput generation、同じopaque input binding identity、device/frame/versionとproducerを照合する。GraphicsのReadBundle/ReadDeclaration authorityを使い、producer依存を返却宣言へ継承し、pass.Sample等の使用でread useを登録する。VisitChildrenの列挙順をindexと見なしたりobject castで資源を取り出したりしない。lookupはGPU bytesを公開せず、PlanningからDrawingへの逆依存を追加しない。
- **所有権**: frameは入力受付時にimmutable input generation、snapshot identity、arena/viewと資源使用権の親leaseを一つの台帳へ登録する。zero-copy range/index viewは親をpinし、分岐の最後のCPU評価だけで返さず、全GPU使用・全開始taskのdrain・失敗回収まで保持する。read guardを早期返却する場合は先に独立不変snapshotと使用leaseを取得する。

Drawingのauthorityは、資源directory登録前に全entryを走査し、有限のMaxResourceEntries、MaxImages、MaxReferencedBindings、MaxRetainedBytesを予約する。全entryのframe/device/schema/producer/binding identity、physical alias、独立use leaseと推移closureを照合し、一つでも不正ならtokenを公開せず部分登録も実行しない。Root bundleは検証済DrawingResourceDirectoryToken2Dを認識し、Coreの登録済authorized validatorを必ず呼ぶ。一般ユーザーが同じtokenやvalidatorを捏造できない発行権限と同frameのbindingを必須にする。

- **呼出し上限**: authorityはinvocationごとに有限のMaxEntriesPerInvocationとMaxLookupOperationsで制限viewを作り、ループの反復とlookupを課金する。画像だけでなくsampler/mask/paintの参照とclosure全体を事前走査する。
- **物理課金**: 同allocationのretained bytesはdedupして一回、全entryと参照binding・仕事量はそれぞれ計上する。whole-table物理露出は全登録descriptorを含めて別検証し、directory通過をtable容量やalias検査の免除にしない。
- **境界例**: MaxImages=65かつ他の全予算に余裕がある65枚sceneを受理し、MaxImages=64の65枚sceneは登録前に拒否する。zero-entryも構造検証を通す。default/stale token、foreign binding、closure欠損はCPU processor開始前に拒否する。一般user bundleにDeviceを65個置いた場合は従来どおり拒否する。

#### 入力依存の分岐を構成する公開境界

DrawingPipelines.Compose/Buildは、有限のroute定義と上限を捕捉する専用の新しい構成APIとし、入力個数に依存する呼出しを同じrunへ展開する。

- **定義時**: ComposeはValidate/ScanStructuralStage、SelectRoutesStage、SelectedDecoderRanges、作者のdecode Stageと後続Stage群、StableMerge、任意のBatchPlan/EmitBatch、LayerEffectCompositeを一つのDrawingPipelineDefinition2Dへ固定する。registry、全route factory、context要件とschema、および最大command/kind/decoder/range/invocation/node/arena bytesをBuild前に確定する。これは固定DAGのGraph.Stageだけで可変個数を自動展開できるという主張ではなく、定義visitor/runtimeにbounded expansionを追加する契約である。
- **呼出し時**: Rendererはbundleをそのtemplateへ一回Invokeする薄いfrontendである。Pipeline内部のValidate/Scanがscope tree・clip/save/layer/backdrop境界を作り、SelectRoutesがsnapshot-bound override優先、なければtyped defaultを選ぶ。検証済みtyped range/index viewを有限routeへ分岐し、元ordinalとsnapshot、source producer、TContextを全出力へ伝える。
- **展開時**: 事前予約した上限内でroute templateのinvocation identityとtyped edgeを同じframe/run/provenance台帳へ登録し、ordering edgeとpublication scopeを固定してからGPU計画をfreezeする。単command templateはこの内部展開のleafであり、whole-input Pipelineの代用ではない。未知route、cycle、foreign edge、上限超過は展開・確保前に拒否する。freeze後の未知node追加や独立pipeline.PrepareAsyncの再帰呼出しによるforeign ValueLease接続は禁止する。
- **範囲と合流**: SelectedDecoderRangesは選択済route identityとそのcommand集合、scope・依存・capacityを境界に、連続した元順のmixed stream viewを一つのdecoder Stage invocationへ渡す。種類で事前分割しない。同型runと単commandは共通decoder契約の明示specialization/adapterであり、mixed入力をそれらへ強制展開しない。decoderは任意のHost/Device/bundle IRへ変換し、作者の後続Stageが種類横断のgeometry・tile bin・coverage・paint最適化を行える。packet出力を選んだ構成だけがBatchPlan/EmitBatchへ進み、画像/resolved寄与は別発行境界となる。各出力は元ordinalとscopeを保持する。
- **順序**: 独立してreadyなbranchだけを並列評価する。StableMergeはroute完了順ではなく元のpainter ordinalとscope treeで合流し、scene全体のroute別sortを行わない。group opacityはgroup完成後、backdropを含む結果はReplaceWithBackdropで置換する。二つの半coverage描画はalpha 0.75を維持する。

~~~text
Canvas / retained scene
  → 入力adapter（tape + typed payload + geometry/paint/state/placement + opaque resources）
  → 一度Buildした一つのDrawing Pipelineへ入力bundleをInvoke
      Validate/ScanStructuralStage → snapshot-bound decoder/pipeline選択
      → SelectedDecoderRanges（同routeの元順mixed stream。type分割しない）
      → decode Stage（任意typed IR）→ 作者Stage群（種類横断最適化も明示構成）
      → StableMerge（元ordinal）→ 任意BatchPlan/EmitBatch、または画像/resolved寄与
      → 共通LayerEffectComposite → Device<ImageSchema>
  → 同じframeの共通GPU計画 → 明示実行 → 完了・drain・退役
~~~

#### decoder範囲と任意のsingle-Draw batch契約

選択decoderが扱う命令集合を一回のStage入力へ渡すことと、後段のrecordを一Drawへまとめることを別契約にする。decoderはcomputeのみ、複数Draw、共通IRのCPU処理も明示選択でき、最適化境界はGPU一Drawに限定しない。

- **変更前**: 基準コミットの src/Graphics/Lumyte.Graphics.Drawing2D/Execution/Renderer2D.cs のTakeBatchは同型の連続列、TakeBuiltinBatchは組込み異種列を扱い、Rendering/PreparedRecordBatch2D.cs のPage.RecordとDrawはrecord pageを記録する。SPIR-VはReservation.Drawの6頂点×count instances、非SPIR-Vはrecordごと6頂点×1 instanceのloopであり、既存batchという名称だけでは一Drawを保証しない。既存record batchingを出発点とするが、公開typed stage構成と共通IRの新batch契約は基準コードにはない。一render pass・一Submitを一Drawと読み替えない。
- **SameTypeRun specialization**: 一種類だけを登録したdecoderではA,A,Aを一つの型付きrun viewで一preparerへ渡せる。params、transform、paintの違いはview内に保持し、GPU emitter互換性は別に判定する。空列はrun/Drawとも0、一命令も正規run、大列は有限capacityで切る。同型でもroute変更時は準備runを切り、同family/ABIへ準備できた場合だけ後段で再合流できる。clip、layer、family/dependency境界も明示する。非連続Aを集めてA,B,AをA,A,Bへ変えない。
- **MixedDrawFamily**: 作者供給のprecompiled raster artifact、record schema/ABI、typed packet codec、preparerとemitter factoryを有限familyへ固定する。Rect/Circle/Imageのrecordをkind tagとoffsetで評価する作者shaderなら、通常quadの6頂点×N instance、または事前定義indexed familyの一Drawで発行できる。family局所dispatchは明示ABIであり、Core/Rendererの既知11型switchへ戻さない。shader JIT、自動shader融合、未知kernelの後付けはしない。
- **準備と結果**: preparerはgeometry/paint/clip payloadとproducer依存を準備し、Drawを発行しない。DrawingCommandResult2Dの第3variantをdeferred packetとし、既存画像・resolved buffer variantと区別する。packetは複数ordinalを持てるが各logical drawの意味を失わない。画像leafを先に個別描画して最後に一回compositeしても、混合命令自体の一Draw発行ではない。

**互換性**は型の一致ではなく、一Drawで同じnative状態と描画意味を実現できるかで判定する。

- **compatibility key**: physical target allocation・attachment/render-pass scopeと連続write-lineage/root incoming version、pipeline artifact/device generation/record ABI、topology/index format、sample layout/countとper-draw resolve、color/alpha/precision、fixed blend/operation/composition、descriptor/table rolesとnative bindings、native clip/scissor/stencilを照合する。ROI/coverage、barrier、producer依存とresource budgetも検査する。異型でも同familyなら合流でき、同型でもkeyが違えばsplit/rejectする。
- **versionの集約**: 通常のlogical write v1→v2→v3をoutput version単純同値で全件splitしない。外部から読まれない中間versionだけをbatch内部へ集約してfinal versionを公開する。外部GPU/CPU/別passが中間versionを読む場合はflushまたはpreservation copyで保持する。
- **record可変状態**: familyがper-record clipやtexture/sampler directory indexを明示実装する場合だけ差を許す。native binding変更が必要ならsplitする。全closure、physical whole-table exposure、65画像の専用予算、一般bundle子総数64とlookup/pin上限を緩和しない。layout range/element stride/ABI、default/foreign/stale/readiness/writer provenanceは診断対象にする。
- **painter順**: instance/primitive順とfixed-function SourceOverが当該backend/familyで重なりにも成立すると検証された場合だけ一Drawを許す。同Draw内instance間のshader storage書込み順やbackdrop read順は仮定しない。各logical drawのcoverage×paint×clipをresolve後にSourceOverし、半coverage不透明二描画は0.5 + 0.5 × (1 - 0.5) = 0.75を保つ。中間画像一枚/命令は不要で、共有coverage/record bufferとper-instance resolveでもよい。
- **flush**: backdrop copy/effect、layer/save-group opacity、ReplaceWithBackdrop、mask dependency、target sample feedback、明示barrier、CPU readback、epoch切替、外部可視intermediate versionはbatchを閉じ、必要copy/root preserveを宣言する。

**policyと診断**はsingle-Drawの保証範囲と分割理由を公開する。

- **保証範囲**: SingleDrawRequiredは各計画entryのEmitBatchDrawCount=1を保証する。AllowOrderedSplitも各entryは一Drawであり、違いは互換性不一致で複数entryを認めるかである。計画上のPreparationDrawCount、ComputeDispatchCount、PlannedDrawingInvocationDrawCountを分離し、mask等のprepass Drawを隠さない。RequireNoPreparationDrawsは当該drawing invocationの事前Drawを禁止する。scene全体一DrawにはMaxBatchEntries=1、capacity Reject、事前Draw禁止と追加composite Drawの不要性を同時検証し、frameの他componentまで一Drawとは保証しない。

- **admissionとbackend**: 未対応backend/family、未検証ordering、不互換は最初のGPU仕事前に拒否する。明示AllowOrderedSplitだけがfinite visible entriesへ元順序で分割する。capacityのSplitOrdered/Rejectも明示し、不可分一命令の上限超過は確保前に拒否する。MultiDraw/IndirectのN commands、一pass、一Submitを一Drawとしない。算法fallbackはなく、per-record発行も別policyと正確なDraw数を要する。既存SPIR-Vだけで新Wgpu/Browser経路を対応済とせず、供給済WGSL artifactとABI/binding/ordering proofをbounded manifestへ固定する。
- **familyの供給**: artifact/ABI/proofはsource-owned immutable asset manifestから構成し、reflection、schema version、backend support statusと有限容量をBuildで照合する。外部作者も公開asset manifest constructorを使い、sessionがartifact keyとdevice generationへ束縛したleaseを取得する。
- **有限性とphase**: MaxRuns/BatchEntries/RecordsPerDraw/TotalRecords/NativeDraws、typed payload bytes、vertices/indices、descriptors/bindings、scratch bytesをchecked有限値で指定し、array生成・packing・plan expansion前に予約する。初期CPU metadataによるpartitionをDeclare登録後のcompileで確定し、GPU payloadは既知recipe slotだけを埋める。freeze後の未知node/shader追加は不可。table/PSO/upload/native準備はepoch Prepare、Recordは既知prepared operationだけでallocation/table成長を行わない。
- **保持と診断**: input親leaseと共有GPU producerを全completion/drainまでpinする。cache keyはfamily/codec/policy/version/device generation/clip/override/snapshot/registryを含む。不変planを同frame/run/lifecycle authorityへ束縛する。ordinal、family/ABI、command/run/batch数、planned/emitted Draw数、preparation Draw/dispatch数とsplit reasonを公開する。Inspectはcompile済み一drawing invocationの全structured IRを対象とする計画予測だけであり、raw/他componentを含むframe全体の保証ではない。Recordedは別の実record snapshotを返し、未観測/未完了総数はnull、既知0件だけを0とする。実発行数はGPU完了証拠ではない。default/foreign/stale/closed、layout/stride/ABI/readiness/writer不正はNativeRecord前に拒否する。

変更後は作者がmixed streamのdecoder Stageと任意の後続Stageを公開APIで構成し、一度Buildしたwhole Drawing PipelineをRendererへ直接渡す。「2Dコマンド別の経路と再利用」のRect/Path例を主構成とする。DrawingBatchBuilder2D.Runは一種類decoderのspecializationだけであり、共通emitterへ二つのtyped preparerを接続するだけでは、種類横断Stageの代用にならない。

- **runとdirectory**: DrawingDecoderInput2Dとその同型specializationであるDrawingCommandRun2Dはcommand数に比例するopaque bundle子を作らず、数値metadata/rangeと共有validated resource directory、背景producerとpacket payload用validated dependency directoryを保持する。dependency directoryはMaxRuns/TotalRecordsに加えMaxEntriesPerInvocation/MaxLookupOperationsとretained bytesへ課金し、lookupごとにroleと同scope authorityを再検証する。authorityは全entryを有限予算で走査し、元ordinalごとのresource/backdrop role・version・producer indexを検証する。二つのdirectory tokenだけをbundleへ列挙し、一般bundleの子総数64は維持する。65/1000 commandsでも十分なrun/resource/lookup予算なら受理し、未走査のリストを隠す例外にはしない。親snapshot leaseと全producerをdrainまでpinする。
- **symbolic packetとphase**: mixed decoderも初期CPU metadataのcaptured choiceだけでfreeze前に範囲を確定する。GPU-only command payloadはCPU可読metadata、symbolic payload slotとproducer依存を別に宣言し、payload bytesを選択に使わない。全命令kind/decoder数、range数、metadata bytes、directory cardinality/lookup/closureを事前予約する。任意typed IRも宣言済planning recipeへsymbolicに接続し、全family/ABI/shader/slotをCompile前に有限固定する。GPU生成個数は既知ExtentExpr/slotまたはbounded indirect argsだけを埋める。Declare中の隠れたGPU wait、freeze後の未知node追加、opaque値のCPU Readは禁止する。compileのemitter入力はdata-readyなpacketではなく`PlanValue<PreparedDrawPacket2D>`と予約済payload producer slot、固定family/ABI/ordinal metadataである。runの初期CPU metadataから有限partitionを確定するが、Declare中にprocessor評価/GPU waitを要求しない。planning factoryが全recipeとslotをfreeze前に登録し、実行時Prepareは同run authorityのValueLeaseから既知slotだけを埋める。payloadのsymbolic producerもcompile時に接続し、data-ready時に別producerや未知recipeを差し込まない。
- **公開Stageの接続**: mixed作者はDrawingPacketPreparation2D.Prepare(inputLease, irLease, recipe)で任意IRを固定ABIへ接続できる。recipeはBuild前に捕捉し、planning factoryがDrawingPacketPlanning2D.Declareで同じsymbolic input/IRと有限slotをfreeze前に宣言する。Prepareはその同じslotをinput generation・元ordinal・schema/layout・producer・context binding一致で埋めるだけであり、Declare/Compile中に実IRを読まずGPU待機もしない。mixed資源lookupはDrawingResourceLookup2D.Image/Samplerへinput lease・元ordinal・member tokenを渡し、単commandと同じrole/identity/producer検証を使う。scope treeはDrawingDecoderMetadata2D.Scopesで公開する。外部preparerのprocessorはDrawingPacketPreparation2D.Open(lifecycle, services.Graphics).Prepare(runLease, codec)でcontext-owned packetを公開できる。独自geometry/paint/clipのStageは同じrun入力から分岐し、既知GPU producerをpacketへ依存として保持する。planning factoryがDeclare前から有限recipeを記述し、Prepareは既知slotを埋めるだけである。emitter factoryのDeclareはcompile中のsymbolic共通planning scopeだけを使い、DrawQuadInstancesまたはDrawIndexedFamilyで固定recipeを一回宣言する。freeze前にentryごとのDraw recipe数を数え、strict entryで0/2以上、quad/indexed二重呼出しを拒否する。native Record/Submit、service locator、旧Graph.Run呼出しは行わない。

主例のfinishShapesのplanning factoryでは、次のDeclare本体を実装する。factoryは既述のDescribe/Createも実装し、recipeはconstructorで受け取る初期化済み不変fieldである。processorは同じrecipeをPrepareへ渡し、Publishで同じ終端slotを埋める。これは主例と同じIR、元入力の順を持つ二入力planning factoryの変更後例である。

~~~csharp
// IGraphicsStagePlanningFactory<IGraphicsStageContext,
//     Host<ShapeSpanSchema>, DrawingDecoderInput2D<RectPathSet>, DrawingDecoderResult2D>
public PlanValue<DrawingDecoderResult2D> Declare(GraphicsPlanBuilder builder,
    IPipelineContextFactory<IGraphicsStageContext> contexts,
    PlanValue<Host<ShapeSpanSchema>> ir,
    PlanValue<DrawingDecoderInput2D<RectPathSet>> input)
{
    var packet = DrawingPacketPlanning2D.Declare(builder, contexts, input, ir, recipe);
    var ordinals = DrawingPacketOrdinalManifest2D<RectPathSet>.AllInputOrdinals();
    return DrawingDecoderPublication2D.Declare(builder, contexts, input, packet, ordinals);
}
~~~

- **結果のsymbolic合流**: RegisterDecoderが受けるtemplateの出力edgeはPlanValue相当のDrawingDecoderResult2Dとして同runへ登録される。Composeはそのedgeから元ordinal directoryの宣言済schema/slotを読み、StableMergeと共通LayerEffectCompositeの依存edgeへ接続する。実結果の列挙・CPU Readで構造を推測しない。DrawingDecoderPublication2D.Publishはその終端edgeに予約済みの全ordinal slotだけを埋め、foreign/欠落/重複/未予約producerを拒否する。packetのsymbolic出力は公開DrawingDecoderPublication2D.Declareでこの終端へ明示接続する。AllInputOrdinalsの不変対応規則をcaptured CPU metadataの全元ordinalと宣言済packet ordinal mapへ展開し、重複・欠落・missing producerをfreeze前に拒否する。実IR/packet読出しや別scopeのlease接続で構造を推測しない。
- **選択と接続**: decoder、Run、単command Register/LeafAdapterは同じDrawingPipelineRoutesBuilder2Dの一つのadmission manifestへ登録する。選択はsnapshot-bound個別override、なければ型別既定の一段階だけであり、batch側の別default/priority表を作らない。Run/LeafAdapterは同registryへ明示adoptしてから使い、duplicate/missingを部分宣言前に拒否する。LeafAdapterだけが各要素のMetadata/Resources/Backdropを同run authorityで投影する。packetだけがmixed single-Draw候補、画像/resolved結果は別発行境界である。
- **列の例**: Rect,Path,Rectの両型の既定が同じRectPath decoderでscope/dependency/capacity互換ならmixed範囲は一つ、RectPathStageは一回だけ呼ばれR,P,Rを元順で受け取る。共通geometry/coverage/paint IRへ変換・最適化できるが、後段一Drawは別途backend/family条件を要する。Pathだけ別routeへoverrideすれば[Rect]/[Path]/[Rect]の三範囲となる。同型でも選択routeが異なれば切り、異型でも同じrouteなら事前type分割しない。他decoderを跨いだgatherは明示non-overlap証明と意味論契約がなければ禁止し、既定は連続元順partitionだけとする。

#### 2Dコマンド別の経路と再利用

一度BuildしたDrawing Pipelineが入力全体を受け、各commandの方式選択を保ったまま、選択decoder/pipelineの担当集合を元順の範囲として同じframeへ有界展開する。

- **登録と型**: 主APIのRegisterDecoderはfactory発行`DrawingCommandMember2D<TSet,TCommand>` tokenで担当集合を定義し、`DrawingDecoderInput2D<TSet>`を受ける事前解析済専用templateを登録する。既存FillRectCommand2Dへユーザー定義TSetのinterface制約を後付けしない。tokenがschema所属の型付き証拠であり、未知/nonmember・foreign/stale token・重複memberを拒否する。各memberのdefault/overrideは同一decoder route identityへ結ぶ。`Register<TCommand>`は単command specializationであり、正確な`DrawingCommandPipelineRequest2D<TCommand>`入力、DrawingCommandResult2D出力、TContextを持つtemplateから型付きkeyを返す。`SetDefault<TCommand>`で種類ごとの既定を一つ指定してFreezeする。異なるcommand入力や不足したcontext能力はコンパイルエラーとし、object選択やruntime castへ逃がさない。登録・Freezeは送信しない。
- **個別選択**: DrawingPipelineOverrideBuilder2D(scene, routes)はsnapshot identityと不変registry identity/revisionへ束縛する。`Set<TCommand>`(ordinal, key)はscene全体の記録順ordinalで対象を指し、actual command型を検証する。Freezeしたmanifestへ型付きroute keyとordinalを保存し、immutable command payloadへnative ownerやIDisposable templateを格納しない。同じindexの別snapshotへの再利用は禁止する。
- **検証と失敗**: default値key、未登録・foreign・stale key、異session/世代、異registry、範囲外ordinal、actual command型不一致、重複Set、重複default、missing routeを明示的に拒否する。builderで可能な検査を即時に行い、Declareは全command・manifest・templateの所属と必要能力を部分宣言より前に再検証する。未対応commandを飛ばしたり単一算法へfallbackしたりしない。拡張commandも明示登録を要する。
- **背景入力とprojection**: frame-local requestはCPU可読metadata、opaqueなResourcesとoptional `Device<ImageSchema>` Backdrop、その対応BackdropVersionを持つopaque IPipelineBundleとする。immutable sceneへDeviceを格納しない。共通側が必要な背景snapshot copyを同じframeのparent passとして宣言し、そのproducerからrouteの背景readへ依存を張る。RequiredBackdropVersionと実入力version・frame/target/ROIを一致させ、背景が必要なのに欠ける場合は拒否する。背景なしはImageとVersionの双方なしとして表す。DrawingCommandInputs2D.Metadata/Backdropは本ADRで追加する公開typed projection stageであり、前者だけがCPU可読metadata portを公開し、後者はopaque背景portを保持する。CPU geometryはmetadata portのみを受け、request全体をlifecycle.Readで読むことは禁止する。
- **公開境界**: projectionのprocessorはGraphicsStageCapabilities.ReadBundle(lifecycle, input)を使う。Planning assembly側がCore assemblyの公開ReadDeclarationへBind時の正確なauthorityを渡し、Coreがleaseのrun/node/scopeを確認してValidateDeclarationReadで全opaque子のframe/世代・producerを検証する。通常Readはこの宣言view経路を使わずDevice/bundleを拒否し続ける。Metadata projectionはDrawingCpuInputs2D.Payloadで検証したpayloadを持つmetadataだけを新しいCPU値として公開し、背景projectionは依存を引き継ぐopaque値を公開する。任意CPU stageが背景を画素として読めるAPIではなく、GPU bytesは明示Downloadなしに得られない。
- **入力scope**: `DrawingCommandPipelineRequest2D<TCommand>`は型別のcanonical CPU payloadとcaptured DrawRequest2Dを含むMetadataを持つ。raw command内のGPU参照はresource indexへ分離し、opaque資源portを必要Stageへ明示接続する。後者はdrawing state、clip ancestry、sample座標とtarget、color/alpha、ROI、painter order、必要backdrop versionを全て含む不変の意味論入力である。Geometry/Coverage/Paintの分離でもこの入力を必要stageまで渡し、geometry-only入力で代用しない。
- **出力と合成**: 各decoderの任意IRは作者Stage群で最終的にDrawingDecoderResult2Dへ揃える。これは各元ordinalのDrawingCommandResult2Dをvalidated directoryに保持する終端bundleであり、途中IRをこの型へ固定しない。単command specializationではDrawingCommandResult2Dへ揃える。これは画像、ResolvedDrawContribution2D、またはDraw未発行のPreparedDrawPacket2Dのいずれか一つと、明示的なComposition2D（SourceOver / ReplaceWithBackdrop）、BackdropVersion?を持つopaque IPipelineBundleであり、CPU可読ではない。共通合成側が実際のsample/target、ROI、color/alpha、resolve scope、順序とbackdrop versionを照合してから合成する。SourceOverは背景を含まないresolved寄与、ReplaceWithBackdropは要求された正確な背景versionを既に含む寄与とする。画像経路でもbatchの寄与経路でも同じ条件を適用する。背景不足・古いversion・矛盾するtagを拒否し、単なる`Device<ImageSchema>`ではこの区別を隠さない。画像/Contributionはroute内部でper-draw resolveを完了する。packetはfamilyの明示resolve recipeを保持し、EmitBatchが同じper-draw resolveを保証する。未解決値をresolved variantと偽装しない。
- **共通の描画意味**: clip、save/restore、layer、group opacity、backdrop、painter orderはDrawing PipelineのScan/StableMerge/LayerEffectCompositeが所有する構造であり、leaf routeが独立実行・再配列しない。同一routeごとにscene全体をsortせず、隣接commandまたは独立性を証明できるものだけbatch化する。重なる二つの半coverage不透明描画はper-draw resolve後のsource-overでalpha 0.75を維持する。既存11 leafにDrawTextはなく、文字はglyphをpath/image/mask等へ正規化した後のroute、または明示登録した拡張型で扱う。
- **所有と失効**: registryはtemplateを借用する不変metadataである。session・template一式をloop外で保持し、frameのbindingと使用leaseは正常退役または失敗後のdrain/回収まで保持する。batch/cache identityはregistry identity/revision、選択routeとtemplate identity、snapshot/override identity、captured state、device世代を含み、route変更ではsnapshotに関連する準備結果とretained cacheをstaleにして再評価する。新registryを同じsnapshotへ使う場合もmanifestを作り直し、cache missにする。
- **有限性と実行**: registry/manifest挿入、snapshotコピー、template展開の前に有限予算を予約する。宣言中の失敗はframeを無効化して部分実行を拒否し、開始済み仕事とownerを台帳で保持・回収する。独立tableやexecutorは作らず、最後の共通plan.ExecuteAsyncだけが一回の実行を所有する。

入力全体の流れは「入力依存の分岐を構成する公開境界」の図を正本とする。payload codecはraw記録の数値safe view正規化、command decoderは一種・mixed・whole-streamから作者typed IRへの変換、任意packet codecは固定familyのGPU record packingを担い、三者を同一視しない。RectをPathへ正規化するなどの算法は作者が精度・clip/paint/state/ROI/alpha仕様を保つと明示した場合だけ選ぶ。runtime変換・fallback・JITは行わない。

次は提案する主構成である。RectPathStage等の初期化済み作者Stageと予算を受け取り、全defaultを明示する。RectPathSet/ShapeSpanSchemaは作者定義であり、全11種類やstroke/meshを自動対応にしない。CPU geometryをGPU decoderへ交換する場合も同じtyped grammarを使い、Host/Deviceの間は明示Upload/Downloadを接続する。

~~~csharp
using Lumyte.Pipelines;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Planning;

// 作者宣言: public sealed class RectPathSet { }
// 作者宣言: public sealed class ShapeSpanSchema : ISchema { }
// rectPathStage: IStage<IGraphicsStageContext, DrawingDecoderInput2D<RectPathSet>,
//     Host<ShapeSpanSchema>>。一回のPrepareAsyncがmixed入力全体を受ける。
// finishShapes: IStage<IGraphicsStageContext, Host<ShapeSpanSchema>,
//     DrawingDecoderInput2D<RectPathSet>, DrawingDecoderResult2D>。入力provenanceも明示接続。
// separateRect/separatePath: IPipelineTemplate<IGraphicsStageContext,
//     DrawingDecoderInput2D<RectPathSet>, DrawingDecoderResult2D>。明示別算法の完成定義。
var setBuilder = new DrawingCommandSetBuilder2D<RectPathSet>();
var rectMember = setBuilder.Member<FillRectCommand2D>();
var pathMember = setBuilder.Member<FillPathCommand2D>();
var set = setBuilder.Freeze();
var g = new PipelineTemplateBuilder<IGraphicsStageContext, DrawingDecoderInput2D<RectPathSet>>(pipelineBudget, inputDescription);
var spans = g.Input.Then(rectPathStage);
var finished = g.Stage(finishShapes, spans, g.Input);
var sharedTemplate = g.Build(finished);
var registry = new DrawingPipelineRoutesBuilder2D<IGraphicsStageContext>(session);
var shared = registry.RegisterDecoder(set, sharedTemplate);
var rectOnly = registry.RegisterDecoder(set, separateRect);
var pathOnly = registry.RegisterDecoder(set, separatePath);
registry.SetDefault(rectMember, shared);
registry.SetDefault(pathMember, shared);
var drawingRoutes = registry.Freeze();
var definition = DrawingPipelines.Compose(drawingRoutes, drawingLimits);
var wholePipeline = DrawingPipelines.Build(definition, pipelineBudget);
var renderer = new Renderer2D<IGraphicsStageContext>(session, wholePipeline);
// sceneはordinal 0=Rect, 1=Path, 2=Rect。overrideなしなら共有Stage一回がR,P,Rを受ける。
var choices = new DrawingPipelineOverrideBuilder2D<IGraphicsStageContext>(scene, drawingRoutes);
choices.Set(1, pathMember, pathOnly); // Pathだけ別方式。[R]/[P]/[R]の三invocation。
var overrides = choices.Freeze();
var frame = session.CreateBuilder(pipelineBudget, new("core.unit", 1, "unit", 1, 0));
var contexts = new GraphicsContextFactory(frame);
DrawingResourceDirectoryValidator2D.Register(contexts, drawingLimits.Resources);
var inputs = DrawingInputs2D.FromSnapshot(frame, scene, overrides);
var output = renderer.Declare(frame, inputs, contexts);
frame.AsRenderGraph().Export(output);
var executable = await frame.CompileAsync(ct);
using var preparedRun = await executable.PrepareAsync(ct);
using var completed = await executable.ExecuteAsync(preparedRun, ct);
completed.Dispose();
preparedRun.Dispose();
await executable.RetireAsync();
frame.Dispose(); // Compile成功後は非所有。回収はplanが担当。
contexts.Dispose(); // 失敗時は既存Drain/回収契約どおり保持する。
~~~

RectPathStageのprocessorは`services.Graphics.ReadBundle(lifecycle, input)`で宣言viewを借り、view.Metadata.Commandsの順でMember一致を検査してMetadata.Payload(span, rectMember/pathMember)を取得できる。`view.Metadata.Is(span, member)`で型を判定し、投影したmetadata.CommandSpanを`metadata.CpuViews.FillRect`または`FillPath`へ渡す。作者のfinish processorは第二入力の元decoder input leaseも明示的に受け、`DrawingDecoderPublication2D.Open(lifecycle, services.Graphics).Publish(inputLease, results)`で元ordinalごとの結果を公開する。CPU入力だけをMetadata projectionから公開し、opaque Resources/DependenciesはCPU Readしない。FillRect/FillPathの名前付きpayload viewと全DrawRequestを保ったままShapeSpanSchema/coverage/tile IRへ変換できる。whole-stream decoderも全対応memberを同じsetへ登録し、scope treeを保持する一範囲として明示構成できる。ただし意味論hazard/capacityの分割義務は免除されない。

外部作者もpayload Codec登録→command-set factory token→IStage.Factory→Describe/Create→IStageProcessorの同じ経路を使う。GPU decoderは同じfactoryにIGraphicsStagePlanningFactoryを実装し、definition visitorの1〜6入力typed edgeから既知recipeを宣言する。特定shader型のwhitelist、object戻り値、string selector、service locatorを使わない。

次の変更後例は単command decoder specializationであり、mixed主APIをこの構成へ分解する指定ではない。FillRectの高速・精密経路を同じ入力型で構成する。stagesは作者が供給する初期化済みIStage群、schemaは作者定義である。

~~~csharp
using Lumyte.Pipelines;
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.Drawing2D;

// metadata = DrawingCommandMetadata2D<FillRectCommand2D>（CPU可読）
// Geometry: metadata → Host<GeometrySchema>
// Coverage: (Host<GeometrySchema>, metadata) → Device<CoverageSchema>
// Paint: (Device<CoverageSchema>, metadata, DrawingResourceInputs2D) → Device<SamplePaintSchema>
// Resolve: Device<SamplePaintSchema> → Device<ImageSchema>
// Contribute: (Device<ImageSchema>, metadata, DrawingBackdrop2D) → DrawingCommandResult2D
// 背景を必要とする算法はopaque背景portをPaint等にも明示的に接続する。
// Contributeも作者提供stage。合成mode/versionを明示し共通結果へ揃える。
var g = new PipelineTemplateBuilder<IGraphicsStageContext,
    DrawingCommandPipelineRequest2D<FillRectCommand2D>>(pipelineBudget, inputDescription);
var metadata = g.Input.Then(DrawingCommandInputs2D.Metadata<FillRectCommand2D>());
var backdrop = g.Input.Then(DrawingCommandInputs2D.Backdrop<FillRectCommand2D>());
var resources = g.Input.Then(DrawingCommandResources2D.Resources<FillRectCommand2D>());
var geometry = metadata.Then(stages.Geometry);
var coverage = g.Stage(stages.Coverage, geometry, metadata);
var paint = g.Stage(stages.Paint, coverage, metadata, resources);
var image = paint.Then(stages.Resolve);
var contribution = g.Stage(stages.Contribute, image, metadata, backdrop);
var fastFillTemplate = g.Build(contribution);
// preciseFillTemplateBuiltは同じrequest/result型、imageTemplateBuiltはDrawImageCommand2D入力。
var preciseFillTemplate = preciseFillTemplateBuilt;
var imageTemplate = imageTemplateBuilt;
var registry = new DrawingPipelineRoutesBuilder2D<IGraphicsStageContext>(session);
var fastFill = registry.Register<FillRectCommand2D>(fastFillTemplate);
var preciseFill = registry.Register<FillRectCommand2D>(preciseFillTemplate);
var drawImage = registry.Register<DrawImageCommand2D>(imageTemplate);
registry.SetDefault<FillRectCommand2D>(fastFill);
registry.SetDefault<DrawImageCommand2D>(drawImage);
var drawingRoutes = registry.Freeze();
// 既知routeと有限上限を定義時にcapture。内部にscan/router/mergeを持つ追加API。
var drawingDefinition = DrawingPipelines.Compose(drawingRoutes, drawingLimits);
var drawingTemplate = DrawingPipelines.Build(drawingDefinition, pipelineBudget);
var renderer = new Renderer2D<IGraphicsStageContext>(session, drawingTemplate);
// template三つとdrawingRoutesは、以後の全frameのdrain/回収までloop外で保持する。
~~~

作者adapterとPaint processorは、上記の正規projectionとlookupをそのまま使う。以下は変更後APIの抜粋であり、PaintのEvaluateAsync内ではmetadata/resourcesはその呼出しの入力lease、lifecycle/servicesは供給されたcontextである。

~~~csharp
using Lumyte.Pipelines;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Planning;

// adapter/Metadata projection内部。spanはcpu.Commandsから得た同generationのentry。
FillRectPayload2D payload = cpu.FillRect(span);
var rect = payload.Rect;
var paint = payload.Paint;
var state = payload.State;
DrawImagePayload2D imagePayload = cpu.DrawImage(imageSpan); // 同generationのDrawImage entry。
var sourceRect = imagePayload.SourceRect;
var destinationRect = imagePayload.DestinationRect;
// geometry等の数値arenaは別途Read<T>。payload自体をRead<T>しない。

// Paint processor内部。CPU Readを許すのはmetadata portだけ。
DrawingCommandMetadata2D<FillRectCommand2D> data = lifecycle.Read(metadata);
// 名前付きpaint viewからrole付き参照を取得。添字とpacked配置を作者が復元しない。
// spanを別invocationから捕捉せず、metadataが保持する検証済CommandSpanを使う。
DrawingImageReference2D imageIndex = data.CpuViews.FillRect(data.CommandSpan).Paint.SourceImage;
PlanImage paintImage = DrawingResourceLookup2D.Image(
    lifecycle, services.Graphics, resources, metadata, imageIndex);
// 作者の共通raster宣言でpass.Sample(paintImage)へ接続し、GPU read useを宣言する。
// imageを使わないpaintはlookupしない。CPUの画素取得や暗黙Downloadは行わない。
~~~

次の例ではsceneのordinal 0がFillRect、1がDrawImage、2がFillRectである。0だけ精密経路にし、1と2は種類別の既定を使う。scene生成と独立使用lease取得は省略する。

~~~csharp
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Planning;

var choices = new DrawingPipelineOverrideBuilder2D<IGraphicsStageContext>(immutableScene, drawingRoutes);
choices.Set<FillRectCommand2D>(0, preciseFill);
var overrides = choices.Freeze();
var frame = session.CreateBuilder(pipelineBudget, new("core.unit", 1, "unit", 1, 0));
var contexts = new GraphicsContextFactory(frame); // frameごとに新しく束縛する。
DrawingResourceDirectoryValidator2D.Register(contexts, drawingLimits.Resources);
DrawingInputBuffers2D inputs = DrawingInputs2D.FromSnapshot(frame, immutableScene, overrides);
PlanImage output = renderer.Declare(frame, inputs, contexts);
frame.AsRenderGraph().Export(output);
var executable = await frame.CompileAsync(ct);
using var preparedRun = await executable.PrepareAsync(ct);
using var completed = await executable.ExecuteAsync(preparedRun, ct); // precise FillRect → DrawImage → fast FillRectの順。
// 次frameは新しいframeとfactoryを作る。同一snapshot/routesのmanifestは再利用できる。
completed.Dispose();
preparedRun.Dispose();
await executable.RetireAsync();
frame.Dispose(); // Compile成功後は非所有。回収はplanが担当。
contexts.Dispose(); // 正常退役後。失敗時はDrain/世代退役の回収まで保持する。
~~~

- **有限上限の供給**: drawingLimitsはアプリが起動時に明示供給するDrawingExpansionLimits2Dである。command/range/invocation/node/arena bytesの全上限を固定し、BuildがrouteごとのDescribeと照合する。
- **例の寿命**: 失敗・取消し時もfactoryとbindingを未回収ownerより先に解放せず、アプリの回収経路へ保持する。factoryはDeclareへ渡したframeと同じframeへ束縛し、result leaseとdrainまで保持する。
- **型と算法の意味**: HostはCPUが読めるcanonical内容、DeviceはGPU配置とproducer宣言であり画素配列ではない。この例のCPU geometry→GPU coverageは作者の明示選択であり、sample相関・色・clip・group opacity・backdrop契約を保つ。resolve位置を自由に移す指定でも自動fallbackでもない。
- **型の拡張**: 自由なStage contextは`Renderer2D<TContext>`と`DrawingPipelineRoutes2D<TContext>`まで保持する。複合contextのrouteには同じTContextのfactoryを明示供給し、既定GraphicsContextFactoryが追加能力を供給するとは扱わない。

#### 2D・画像効果・地図・文字の境界

CPU記録とGPU算法を分離し、共通計画へ変換してもpainter順・sample・色・各形式の意味を維持する。

- **Canvasとcoverage**: CanvasのCPU記録は不変内容と描画順を保持する。shape/clipは同sample位置で評価し、未resolveのmembership/paint、ResolvedImage、raw MaskImageを別schemaにする。半pixelを覆う不透明描画二回はdrawごとresolveしてsource-overするprofileではalpha 0.75であり、scene末尾一回resolveへ移して0.5に変えない。
- **合成と背景効果**: paint内の隔離Composite、背景とのlayer blend、完成groupへのopacity、背景snapshotのeffect置換を別演算にする。背景効果の境界はeffect*c + original*(1-c)で、単純source-overへ置換しない。
- **SVG・文字**: SVG用paint/filterとCOLR paintの補間空間・alpha・座標・ClipBox・有限領域を保持し、無条件に同じ画像演算へ潰さない。usvgのgroup/paint/clip/mask/filter/patternをadapterで維持し、文字のpaint DAG・foreground座標・同内容の別配置を区別する。
- **地図**: 全tileのcasing→全tileの内線というglobal順、camera-relative精度、ownership clipとAA clipの区別、dash距離、pattern位相を渡す。style評価・label衝突回避・font解析は共通実行基盤に持ち込まない。
- **明示的な融合**: 統合するのは所有と計画であり、自動shader融合ではない。明示fused実装にも分離実装と同じtyped入出力、sample/resolve、color、precision、資源契約を要求する。

### 共通型との接続と実行契約

Drawing assemblyはschema・codec・route・bounded expansion・結果を所有し、一般DAGとnative実行器は所有しない。Lumyte.PipelinesのPipelineBuilder、IStage/Factory/Processor、IPipelineBundle、Host/Device、ValueLease、IPipelineContextFactoryと、Lumyte.Graphics.PlanningのGraphicsDeviceSession、GraphicsPipelineBuilder、GraphicsContextFactory、共通CompiledPipelinePlan、PlanValue/PlanImage、IGraphicsStagePlanningFactory、GraphicsStageCapabilitiesを使用する。Core/PlanningはDrawing型へ逆依存せず、directoryは公開IPipelineResourceDirectoryと登録済validatorの一般境界へ接続する。

- **contextとfactory**: TContextを全Stage・template・routeで保持する。visitorは1〜6入力それぞれのcaptured factoryと同arity typed edgeを渡し、任意IRと不変パラメーターを型消去しない。factoryはbuild依存をcaptureしprocessorはrun間再入可能にする。invocationサービスはEvaluateAsyncの独立引数で借り、可変fieldへ保存しない。
- **配置とprovenance**: Hostはschema付きCPU内容、Deviceは配置・version・producer宣言である。CPU Readは全opaque子を持つ値を拒否し、Graphicsの宣言viewだけが正確なbinding authorityで全子を検証する。ValueLeaseのrun/node/scope/世代、borrow、ownerと二重公開を検査する。一般bundleの深さ16・子総数64を守り、専用directoryも全entry走査と有限予約を省略しない。
- **予算とfreeze**: PipelineBudget.MaxInputElementsをBuildへ明示しDescribeとadmissionで同じ上限を使う。schemaなし入力を1要素と推測せず、中間metadataのOutputMaxElementsとactual <= compiledを照合する。確保・展開前に予約し、初期CPU metadataによる有界展開とGPU recipeをCompileでfreezeする。後段評価は既知slotだけを埋める。
- **実行と保持**: 共通plan.ExecuteAsyncは最初のawait前にone-shot claimし、先行Compile→公開Prepare済みrunのdeferred CPU→epoch native準備→Record/Submit→実GPU完了→必要command退役を行う。二度目・同時呼出し・手動Compile競合と失敗/取消し後の再実行を拒否し次回は新frameを作る。入力親lease、binding、templateと全開始taskをdrain・回収まで保持する。
- **失敗と出力**: 部分宣言失敗でframeを無効にし、待機取消しをGPU取消しとしない。Submit受理不明はownerと予約を隔離し、session.DrainAsyncまたは信頼されたdevice世代退役証明で回収する。証明なしの有限時間解放は保証しない。同期Disposeは暗黙待機せず、cleanup再試行で成功済返却を繰り返さない。Exportはroot指定だけで、次frameへの画像保持はCompile前のframe.ReserveImageExportと成功後AcquireUseを使う。
- **共通GPU契約**: source/readとtarget preserve/writeはversion・range・incoming stateとphysical identityで検査する。外部readerのある旧versionを保持し、whole-table物理露出と参照closureを含めた上限を守る。componentは独立allocator/table/Submitを持たず、native準備とupload/Unmapはepoch Prepareで終えRecordで生成へfallbackしない。

- **application入力の個数**: schemaのないIImmutablePipelineInputのElementCountを1と推測しない。PipelineBudget.MaxInputElementsへ有限の上限を明示し、Buildはその上限でDescribeする。入力admissionで超過をprocessor開始前に拒否する。中間の動的metadataにはproducerのOutputMaxElementsを要求し、同期・非同期の出力公開でもその上限を照合する。scalarとschema由来のextentは別に扱う。Graphics builderのconstructorとDrawingPipelines.BuildはPipelineBudgetを明示引数で受け取る。Buildは専用TemplateBuilderの検証経路でbounded recipe・Describe・slot mapを事前解析済metadataへ固定し、共通builderへのDeclare/Invoke後のCompileが実行ownerを生成する。Describeと実入力admissionは同じMaxInputElementsを使い、GraphicsPlanningBudgetのnative予算から推測しない。

### 契約と API 差分

基準コミットのRenderer2D.cs、DrawingCommandRenderers2D.cs、PreparedDraw2D.cs、PreparedDrawingFrame2D.csとDrawing2D.RenderGraph境界との差分である。以下はDrawing接続assemblyが所有する提案APIであり共通型を再定義しない。

~~~diff
 namespace Lumyte.Graphics.Drawing2D.RenderGraph
 {
     public sealed record LayerOptions2D
     {
-        public Func<ImageEffectSubgraph, EffectImage>? Effects { get; init; }
+        // 不変な意味論DAGを記録する。即時Graph callbackは受け取らない。
+        public ImageEffectGraph? Effects { get; init; }
     }
     public sealed record BackdropEffectOptions2D
     {
-        public required Func<ImageEffectSubgraph, EffectImage> Effects { get; init; }
+        public required ImageEffectGraph Effects { get; init; }
     }
-    public sealed class RenderGraphRenderer2D : IDisposable;
-    public sealed class PreparedDrawingPasses2D : IDisposable;
 }
 namespace Lumyte.Graphics.Drawing2D
 {
-    public sealed class DrawingArgumentPlan2D : IDisposable;
-    public sealed class DrawingCommandRenderers2D;
-    public sealed class PreparedDraw2D : IDisposable
-    {
-        public void Record(IGraphicsCommandBuffer commands);
-        public void Dispose();
-    }
-    public sealed class PreparedDrawingFrame2D : IDisposable
-    {
-        public void Record(IGraphicsCommandBuffer commands);
-        public void AttachSubmission(IGraphicsSubmission actualSubmit);
-        public void Retire();
-        public void AbortUnsubmitted();
-        public void Dispose();
-    }
-    public sealed partial class Renderer2D
-    {
-        public Renderer2D(IGraphicDevice device, DrawingCommandRenderers2D renderers,
-            DrawingResources2D? resources = null, IDisposable? resourceOwner = null,
-            Action? validateResources = null, DrawingRetentionOptions2D? retentionOptions = null);
-        public Renderer2D(IGraphicDevice device, DrawingCommandRenderers2D renderers,
-            DrawingResources2D? resources, IDisposable? resourceOwner, Action? validateResources);
-        public ValueTask<PreparedDraw2D> PrepareAsync(DrawList2D list, RenderTarget2D target,
-            CancellationToken cancellationToken = default);
-        public ValueTask<PreparedDrawingFrame2D> PrepareAsync(DrawingSceneReadLease2D source,
-            RenderTarget2D target, CancellationToken cancellationToken = default);
-        public ValueTask<PreparedDrawingFrame2D> PrepareAsync(DrawingSnapshot2D source,
-            RenderTarget2D target, CancellationToken cancellationToken = default);
-        public DrawingArgumentTableMode ArgumentTableMode { get; init; }
-        public DrawingRetentionStatistics2D RetentionStatistics { get; }
-    }
+    // Drawing assemblyの公開schema。発行元set identity/revisionと正確なcommand型を保持する。
+    public sealed class DrawingCommandMember2D<TSet, TCommand>
+        where TSet : class where TCommand : DrawingCommand2D; // constructor非公開。default/捏造不可。
+    public sealed class DrawingCommandSet2D<TSet> where TSet : class; // Freeze発行のみ。
+    public sealed class DrawingCommandSetBuilder2D<TSet> where TSet : class
+    {
+        public DrawingCommandSetBuilder2D();
+        // 組込み/登録済拡張schemaだけ。重複型とFreeze後の追加を拒否する。
+        public DrawingCommandMember2D<TSet, TCommand> Member<TCommand>()
+            where TCommand : DrawingCommand2D;
+        public DrawingCommandSet2D<TSet> Freeze();
+    }
+    public enum DrawingScopeKind2D { Root, Save, Layer, Clip, Backdrop }
+    public sealed record DrawingScopeMetadata2D(int Index, int? ParentIndex,
+        DrawingScopeKind2D Kind, int FirstOrdinal, int CommandCount, DrawingStateMetadata2D State);
+    // CPU metadataだけ。command schema・元ordinal・captured choice・scope treeを保持。
+    public sealed class DrawingDecoderMetadata2D<TSet> : ICpuPipelineValue where TSet : class
+    {
+        public DrawingCpuInputs2D CpuViews { get; }
+        public IReadOnlyList<DrawingScopeMetadata2D> Scopes { get; }
+        public IReadOnlyList<DrawingCommandSpan2D> Commands { get; }
+        // 同set/input generation/actual型/ordinalとmembershipを照合して投影する。
+        public DrawingCommandMetadata2D<TCommand> Payload<TCommand>(DrawingCommandSpan2D span,
+            DrawingCommandMember2D<TSet, TCommand> member) where TCommand : DrawingCommand2D;
+        public bool Is<TCommand>(DrawingCommandSpan2D span,
+            DrawingCommandMember2D<TSet, TCommand> member) where TCommand : DrawingCommand2D;
+    }
+    public sealed class DrawingDecoderInput2D<TSet> : IPipelineBundle where TSet : class
+    {
+        public DrawingDecoderMetadata2D<TSet> Metadata { get; }
+        public DrawingResourceInputs2D Resources { get; }
+        public DrawingRunDependencyDirectory2D Dependencies { get; }
+        public DrawingBackdrop2D Backdrop(StagePreparationContext lifecycle,
+            GraphicsStageCapabilities graphics, int originalOrdinal);
+        public void VisitChildren(IPipelineBundleVisitor visitor);
+    }
+    public static class DrawingDecoderInputs2D
+    {
+        // opaque入力のauthority検証後、CPU metadataだけを公開する。
+        public static IStage<IGraphicsStageContext, DrawingDecoderInput2D<TSet>,
+            DrawingDecoderMetadata2D<TSet>> Metadata<TSet>() where TSet : class;
+    }
+    public sealed class DrawingDecoderResult2D : IPipelineBundle
+    {
+        // 全ordinalの結果/producerをauthority検証済directoryへ格納。一般bundle64は維持。
+        public DrawingRunDependencyDirectory2D Directory { get; }
+        public void VisitChildren(IPipelineBundleVisitor visitor);
+    }
+    public sealed class DrawingPacketOrdinalManifest2D<TSet> where TSet : class
+    {
+        // 不変の対応規則: 入力の全元ordinalを一つのpacketへ一回ずつ対応させる。
+        // Declareがcaptured CPU metadataとpacket recipeのordinal mapへ展開・検証する。
+        public static DrawingPacketOrdinalManifest2D<TSet> AllInputOrdinals();
+    }
+    public sealed class DrawingDecoderPublication2D
+    {
+        // 実packet/IRを読まず全ordinalの終端directory slotと依存edgeをfreeze前に予約。
+        // default/foreign input・packet・manifest、ordinal重複/欠落、missing producerを拒否。
+        public static PlanValue<DrawingDecoderResult2D> Declare<TContext, TSet>(
+            GraphicsPlanBuilder builder, IPipelineContextFactory<TContext> contexts,
+            PlanValue<DrawingDecoderInput2D<TSet>> input,
+            PlanValue<PreparedDrawPacket2D> packet, DrawingPacketOrdinalManifest2D<TSet> ordinals)
+            where TContext : class where TSet : class;
+        public static DrawingDecoderPublication2D Open(StagePreparationContext lifecycle,
+            GraphicsStageCapabilities graphics);
+        // 全元ordinalが一回ずつ対応することを検証。個数/bytesは確保前に予約する。
+        // Declareと同じ終端slotのschema/layout/input generation/ordinal/producer/contextを照合。
+        // opaque結果の同scope/producer/resolve契約を照合し、context-owned値だけを公開。
+        public ValueLease<DrawingDecoderResult2D> Publish<TSet>(
+            ValueLease<DrawingDecoderInput2D<TSet>> input,
+            IReadOnlyList<DrawingOrdinalResult2D> results) where TSet : class;
+    }
+    public sealed record DrawingOrdinalResult2D(int OriginalOrdinal, DrawingCommandResult2D Result);
+    public readonly struct DrawingDecoderRoute2D<TContext, TSet>
+        where TContext : class where TSet : class; // 同registryの唯一route identity。
+    // CPU viewの要素単位をschemaが固定する。flat packingは必須ではない。
+    public readonly record struct DrawingArenaRange2D(ulong Offset, ulong Count);
+    public sealed class DrawingArenaSchema2D
+    {
+        public uint Version { get; }
+        public uint Stride { get; } // packed wireの場合のbyte stride。
+        public uint Alignment { get; }
+        // 型・index先・数値配置を固定。packed wireはlittle endian。
+        public string Identity { get; }
+    }
+    public sealed class DrawingArenaView2D
+    {
+        public DrawingArenaSchema2D Schema { get; }
+        public ulong Count { get; }
+        // 数値列専用。正確なschema/型/stride、rangeとgenerationを検証。
+        // 参照型command payloadはDrawingCpuInputs2D.Payloadから取得する。
+        public ReadOnlyMemory<T> Read<T>(DrawingArenaRange2D range, DrawingArenaSchema2D schema)
+            where T : unmanaged;
+        // object-backed/packedとも数値列に同じ射影を提供。payload decoderとは別。
+        // GPU handle/ownerは入れない。親入力generationがviewをpinする。
+    }
+    public readonly struct DrawingInputGeneration2D; // 入力adapterだけが発行。defaultは無効。
+    public readonly record struct DrawingCommandSpan2D(DrawingInputGeneration2D Generation,
+        int Ordinal, uint CommandType,
+        DrawingArenaRange2D Payload, int ScopeIndex, int PlacementIndex,
+        ulong RouteKey); // 0はtyped default。非zeroはregistry発行keyだけ。
+    public sealed class DrawingCpuInputs2D
+    {
+        public DrawingInputGeneration2D Generation { get; }
+        public IReadOnlyList<DrawingCommandSpan2D> Commands { get; }
+        public FillRectPayload2D FillRect(DrawingCommandSpan2D span);
+        public FillPathPayload2D FillPath(DrawingCommandSpan2D span);
+        public DrawImagePayload2D DrawImage(DrawingCommandSpan2D span);
+        // 組込みと拡張で共通。generation/type/schema/range/単位/overflow/予算を検証。
+        // object-backed/packed双方でzero-range規則も検査し、decode/保持確保前に予約。
+        public TPayload Payload<TCommand, TPayload>(DrawingCommandSpan2D span,
+            DrawingPayloadToken2D<TCommand, TPayload> token)
+            where TCommand : DrawingCommand2D where TPayload : ICpuPipelineValue;
+        // 低水準診断projection。主作者APIは上のnamed view/token。unmanaged Readの対象ではない。
+        // generation/ordinalとtape entry全体、TCommand、schema/version/rangeを照合。
+        // object-backed viewまたは予約済みpacked decodeで同じCPU payloadを返す。
+        public DrawingCommandPayload2D<TCommand> Payload<TCommand>(DrawingCommandSpan2D span)
+            where TCommand : DrawingCommand2D;
+        public DrawingArenaView2D Payloads { get; } // typed schema単位のsubarena群。
+        public DrawingArenaView2D Geometry { get; }
+        public DrawingArenaView2D Paint { get; }
+        public DrawingArenaView2D State { get; }
+        public DrawingArenaView2D Placements { get; }
+        // snapshot identity/revisionとimmutable generationを保持。CPU内容だけ。
+    }
+    public readonly record struct DrawingImageReference2D(int Index, DrawingInputGeneration2D Generation) : ICpuPipelineValue;
+    public readonly record struct DrawingSamplerReference2D(int Index, DrawingInputGeneration2D Generation) : ICpuPipelineValue;
+    public sealed record DrawingPaintView2D(DrawingArenaRange2D Nodes,
+        DrawingImageReference2D SourceImage) : ICpuPipelineValue;
+    public sealed record FillRectPayload2D(Rect2D Rect, DrawingPaintView2D Paint,
+        DrawingStateMetadata2D State) : ICpuPipelineValue;
+    public sealed record FillPathPayload2D(DrawingArenaRange2D Path, FillRule2D Rule,
+        DrawingPaintView2D Paint, DrawingStateMetadata2D State) : ICpuPipelineValue;
+    public sealed record DrawImagePayload2D(DrawingImageReference2D SourceImage,
+        DrawingSamplerReference2D Sampler, Rect2D SourceRect, Rect2D DestinationRect,
+        DrawingStateMetadata2D State) : ICpuPipelineValue;
+    public sealed class DrawingPayloadToken2D<TCommand, TPayload>
+        where TCommand : DrawingCommand2D where TPayload : ICpuPipelineValue; // registry発行のみ。
+    public interface IDrawingPayloadCodec2D<TCommand, TPayload>
+        where TCommand : DrawingCommand2D where TPayload : ICpuPipelineValue
+    {
+        // 正規化済CPU field readerだけ。raw TCommand/native参照を渡さない。
+        TPayload Decode(DrawingPayloadFieldReader2D fields);
+    }
+    public sealed class DrawingPayloadFieldReader2D
+    {
+        // 登録schemaの名前付きtyped field。object-backed/packed双方で同じ検証。
+        public T Read<T>(DrawingPayloadField2D<T> field); // schemaが数値/純CPU metadataだけを許可。
+    }
+    public sealed class DrawingPayloadField2D<T>; // schema builderが型と単位を固定して発行。
+    public sealed class DrawingPayloadSchema2D
+    {
+        public DrawingPayloadSchema2D(string identity, uint version, ulong maximumDecodedBytes);
+        // Freeze前に名前/型/単位を固定。native-bearing型、重複名、未知単位は拒否。
+        public DrawingPayloadField2D<T> Field<T>(string name, DrawingPayloadUnit2D unit);
+        public void Freeze();
+    }
+    public enum DrawingPayloadUnit2D { Scalar, Bytes, Elements, ResourceIndex }
+    public sealed class DrawingPayloadCodecs2D
+    {
+        public DrawingPayloadCodecs2D(); // 組込みcodecを含む。拡張を追加してFreeze。
+        // Freeze前のみ。未知/重複型、native-bearing payload、無限予算を拒否。
+        public DrawingPayloadToken2D<TCommand, TPayload> Register<TCommand, TPayload>(
+            DrawingPayloadSchema2D schema, IDrawingPayloadCodec2D<TCommand, TPayload> codec)
+            where TCommand : DrawingCommand2D where TPayload : ICpuPipelineValue;
+        public void Freeze();
+    }
+    public sealed class DrawingResourceInputs2D : IPipelineBundle
+    {
+        // authorityが全entryを先に走査・予算予約して発行したdirectory tokenを列挙。
+        // token認識時は登録済authorized validatorを必須とし、未検証listを隠さない。
+        public DrawingResourceDirectoryToken2D Directory { get; }
+        // import ledgerが発行。全image/texture/sampler宣言とproducerを検証する。
+        // samplerの独立使用権も同frame/世代・binding identityへ束縛する。
+        public void VisitChildren(IPipelineBundleVisitor visitor);
+    }
+    public sealed class DrawingInputBuffers2D : IPipelineBundle
+    {
+        public DrawingCpuInputs2D Cpu { get; }
+        public DrawingResourceInputs2D Resources { get; }
+        public DrawingBackdrop2D Target { get; } // 新規透明targetなら双方なし。
+        // 親lease/overrideは同じframe台帳へ登録。全opaque子を列挙。CPU Read不可。
+        public void VisitChildren(IPipelineBundleVisitor visitor);
+    }
+    public static class DrawingInputs2D
+    {
+        // 追加adapter。全buffer/資源親leaseをframeへ登録してから公開する。
+        // コピー/arena拡張前の予算予約が必要。geometryやrouteは評価しない。
+        // 拡張codecはFreeze済registryを指定。全viewで同じ検証を使う。
+        public static DrawingInputBuffers2D FromSnapshot(GraphicsPipelineBuilder frame,
+            DrawingSceneSnapshot2D scene, DrawingPayloadCodecs2D codecs, DrawingResourceLimits2D resources);
+        public static DrawingInputBuffers2D FromSnapshot<TContext>(GraphicsPipelineBuilder frame,
+            DrawingSceneSnapshot2D scene, DrawingPipelineOverrides2D<TContext> overrides)
+            where TContext : class;
+        public static DrawingInputBuffers2D FromSnapshot(GraphicsPipelineBuilder frame,
+            DrawingSceneSnapshot2D scene);
+        public static DrawingInputBuffers2D FromSnapshot(GraphicsPipelineBuilder frame,
+            DrawingSnapshot2D scene);
+        public static DrawingInputBuffers2D FromDrawList(GraphicsPipelineBuilder frame, DrawList2D list);
+        // guardを借用し、全消費終了まで保持するか、独立不変snapshotへcaptureする。
+        public static DrawingInputBuffers2D FromReadLease(GraphicsPipelineBuilder frame,
+            DrawingSceneReadLease2D scene);
+    }
+    // 数値とarena indexだけを公開するcommand型別projection。raw TCommandではない。
+    // image/paint/clip/mask/meshを推移正規化済み。Command型の実体/ownerは保持しない。
+    public sealed class DrawingCommandPayload2D<TCommand> : ICpuPipelineValue
+        where TCommand : DrawingCommand2D
+    {
+        public ReadOnlyMemory<double> Parameters { get; } // command型のschemaが配置を固定。
+        public DrawingArenaRange2D Geometry { get; }
+        public DrawingArenaRange2D Paint { get; }
+        public int StateIndex { get; }
+        // schemaが各slotをimageまたはsampler roleへ固定。paint/state側indexも同じ表。
+        public IReadOnlyList<int> ResourceIndices { get; }
+    }
+    public sealed class DrawingResourceDirectoryToken2D : IPipelineResourceDirectory;
+    // Drawing接続assemblyが同frameのGraphics authorityへ登録する公開境界。
+    public sealed class DrawingResourceDirectoryValidator2D
+    {
+        // GraphicsContextFactoryは登録済validatorを保持。binding authorityが全entryを走査する。
+        // 型名だけによる登録や任意アプリ発行tokenは認めない。
+        public static void Register(GraphicsContextFactory contexts, DrawingResourceLimits2D limits);
+        // 複合context作者にも同じ同frame authority登録を提供。サービス探索は行わない。
+        public static void Register(IStageLifecycleAuthority authority, DrawingResourceLimits2D limits);
+    }
+    public sealed record DrawingResourceLimits2D(int MaxResourceEntries, int MaxImages,
+        int MaxReferencedBindings, ulong MaxRetainedBytes, int MaxEntriesPerInvocation,
+        int MaxLookupOperations); // 全項目有限。0はその種類を禁止する。
+    // 公開作者API。runは数値metadataと検証済directory token二つを列挙する。
+    public sealed class DrawingCommandRun2D<TCommand> : IPipelineBundle
+        where TCommand : DrawingCommand2D
+    {
+        public IReadOnlyList<DrawingCommandMetadata2D<TCommand>> Metadata { get; }
+        public DrawingResourceInputs2D Resources { get; } // 共有validated resource directory。
+        public DrawingRunDependencyDirectory2D Dependencies { get; }
+        // roleはBackdrop等のschema定義role。元ordinalを検証して依存を継承する。
+        public DrawingBackdrop2D Backdrop(StagePreparationContext lifecycle,
+            GraphicsStageCapabilities graphics, int originalOrdinal);
+        public void VisitChildren(IPipelineBundleVisitor visitor);
+    }
+    // authorityだけが発行。snapshot/frame/runに束縛し全entryを事前検証する。
+    // generic bundle子へ可変個数を展開せず、登録済validatorが内部を全走査する。
+    public sealed class DrawingRunDependencyDirectory2D : IPipelineResourceDirectory;
+    // context-owned publicationのみが発行。全ordinal/record range/family/ABI/producerを保持。
+    public sealed class PreparedDrawPacket2D : IPipelineBundle
+    {
+        // 可変producer数もauthority検証済directoryに保持。generic子数64は緩和しない。
+        public DrawingRunDependencyDirectory2D Dependencies { get; }
+        public void VisitChildren(IPipelineBundleVisitor visitor);
+    }
+    public enum BatchEmissionPolicy2D { SingleDrawRequired, AllowOrderedSplit }
+    public enum BatchCapacityPolicy2D { Reject, SplitOrdered }
+    public enum PreparationDrawPolicy2D { ReportSeparately, RequireNoPreparationDraws }
+    public sealed record DrawingBatchBudget2D(int MaxRuns, int MaxBatchEntries,
+        int RecordsPerDraw, int TotalRecords, int NativeDraws, ulong TypedPayloadBytes,
+        ulong Vertices, ulong Indices, int Descriptors, int Bindings, ulong ScratchBytes);
+    public sealed class DrawingRasterArtifact2D
+    { public DrawingRasterArtifact2D(string immutableArtifactKey, ReadOnlyMemory<byte> precompiledAssetManifest); } // 供給済artifactのみ。
+    public sealed class DrawingRecordAbi2D
+    { public DrawingRecordAbi2D(string schemaVersion, ReadOnlyMemory<byte> canonicalAbiManifest); }
+    public sealed class DrawingBackendProof2D
+    { public DrawingBackendProof2D(ReadOnlyMemory<byte> boundedCapabilityManifest); }
+    public readonly struct DrawingBatchFamily2D<TContext> where TContext : class;
+    public readonly struct DrawingBatchRoute2D<TContext, TCommand>
+        where TContext : class where TCommand : DrawingCommand2D;
+    public sealed class DrawingBatching2D<TContext> where TContext : class;
+    public sealed class DrawingBatchBuilder2D<TContext> where TContext : class
+    {
+        public DrawingBatchBuilder2D(GraphicsDeviceSession session);
+        // sessionがartifactを世代付きleaseで取得。未知/未対応ABIをadmissionで拒否する。
+        public DrawingBatchFamily2D<TContext> Family(DrawingRasterArtifact2D artifact,
+            DrawingRecordAbi2D abi, IDrawingBatchEmitterFactory2D<TContext> emitter,
+            DrawingBackendProof2D proof);
+        // 一種類decoder specializationを作るだけ。default/priority表を作らない。
+        // routes.RegisterRunで同じadmission manifestへ明示登録する。
+        public DrawingBatchRoute2D<TContext, TCommand> Run<TCommand>(
+            DrawingBatchFamily2D<TContext> family, IDrawingPacketCodec2D<TCommand> codec,
+            IStage<TContext, DrawingCommandRun2D<TCommand>, PreparedDrawPacket2D> preparer)
+            where TCommand : DrawingCommand2D;
+        // 単command展開は明示選択だけ。画像結果をmixed packetへ偽装しない。
+        public void LeafAdapter<TCommand>(DrawingPipelineRoute2D<TContext, TCommand> route)
+            where TCommand : DrawingCommand2D;
+        public DrawingBatching2D<TContext> Freeze(BatchEmissionPolicy2D emission,
+            BatchCapacityPolicy2D capacity, PreparationDrawPolicy2D preparationDraws,
+            DrawingBatchBudget2D budget);
+    }
+    public interface IDrawingPacketCodec2D<TCommand> where TCommand : DrawingCommand2D
+    {
+        public DrawingRecordAbi2D Abi { get; }
+        public void Encode(DrawingCommandMetadata2D<TCommand> metadata, DrawingPacketWriter2D writer);
+    }
+    public sealed class DrawingPacketWriter2D
+    {
+        // bounded ABI検証付き。native pointerは不可。resource roleは別recipeへ接続。
+        public void WriteNumbers(int offset, ReadOnlySpan<byte> canonicalBytes);
+        public void Image(int offset, DrawingImageReference2D reference);
+        public void Sampler(int offset, DrawingSamplerReference2D reference);
+    }
+    public sealed class DrawingPacketRecipe2D<TIR>
+    {
+        // Build前の不変ABI/record layout/有限slot宣言。native pointer、未知shaderは不可。
+        public DrawingPacketRecipe2D(DrawingRecordAbi2D abi, ReadOnlyMemory<byte> boundedSlotManifest);
+    }
+    public static class DrawingPacketPlanning2D
+    {
+        // Graphics planning factoryからfreeze前に一回宣言。実IR読出し/GPU待機なし。
+        // recipe identity、schema/layout、全ordinal、producer、context bindingをslotへ固定。
+        public static PlanValue<PreparedDrawPacket2D> Declare<TContext, TSet, TIR>(
+            GraphicsPlanBuilder builder, IPipelineContextFactory<TContext> contexts,
+            PlanValue<DrawingDecoderInput2D<TSet>> input, PlanValue<TIR> ir,
+            DrawingPacketRecipe2D<TIR> recipe) where TContext : class where TSet : class;
+    }
+    public sealed class DrawingPacketPreparation2D
+    {
+        // 同invocation authorityでrunをReadBundleし、metadataだけをCPU投影する。
+        public static DrawingPacketPreparation2D Open(StagePreparationContext lifecycle,
+            GraphicsStageCapabilities graphics);
+        // DrawingPacketPlanning2D.Declareが発行した同じ予約slotだけを埋める。
+        // recipe/input generation/ordinal/schema/layout/producer/context identityを完全照合。
+        // 未宣言slot、別invocation、freeze後の新recipe/shader追加を拒否する。
+        public PreparedDrawPacket2D Prepare<TSet, TIR>(ValueLease<DrawingDecoderInput2D<TSet>> input,
+            ValueLease<TIR> ir, DrawingPacketRecipe2D<TIR> recipe) where TSet : class;
+        // 同run/codec/family/ABI/producerと全resource lookupを検証、Draw未発行で公開。
+        public PreparedDrawPacket2D Prepare<TCommand>(ValueLease<DrawingCommandRun2D<TCommand>> run,
+            IDrawingPacketCodec2D<TCommand> codec) where TCommand : DrawingCommand2D;
+        // 実評価時。同invocationの両leaseをauthorityで検証し、予約済slotへだけ公開する。
+        // declared producer/schema/layout/ABI/ordinal一致、readinessと全依存継承が必須。
+        public PreparedDrawPacket2D AttachPreparedPayload<TSchema>(
+            ValueLease<PreparedDrawPacket2D> packet, ValueLease<Device<TSchema>> payload)
+            where TSchema : ISchema;
+    }
+    public interface IDrawingBatchEmitterFactory2D<TContext> where TContext : class
+    {
+        // 共通planning scopeへ既知Draw recipeだけを宣言。native Record/Submit不可。
+        public void Declare(TContext context, DrawingBatchEmission2D emission);
+    }
+    public sealed class DrawingBatchEmission2D
+    {
+        public IReadOnlyList<PlanValue<PreparedDrawPacket2D>> Packets { get; }
+        public DrawingRecordAbi2D Abi { get; }
+        public string ImmutableFamilyIdentity { get; }
+        public IReadOnlyList<int> OriginalOrdinals { get; } // 数値metadata、実packetではない。
+        // planning時に既知producerを予約済slotへ接続。実値を読む操作ではない。
+        // foreign frame/run/producer、ABI/layout不一致とfreeze後の追加を拒否する。
+        public void AttachPreparedPayload<TSchema>(PlanValue<PreparedDrawPacket2D> packet,
+            PlanValue<Device<TSchema>> payload) where TSchema : ISchema;
+        public int RecordCount { get; }
+        // 不変artifact/ABIで固定したquad/indexed recipe。共通IRのnative drawへlowerする。
+        // 一回呼出しは一Draw。freeze前に総recipe数=1を照合、0/二重呼出しを拒否する。
+        public void DrawQuadInstances();
+        public void DrawIndexedFamily();
+    }
+    public sealed record DrawingBatchEntryDiagnostics2D(int FirstOrdinal, int CommandCount,
+        int PlannedPhysicalDrawCount, int PlannedEmitBatchDrawCount, int PlannedPreparationDrawCount,
+        int PlannedComputeDispatchCount, string SplitReason);
+    public sealed record DrawingBatchDiagnostics2D(IReadOnlyList<DrawingBatchEntryDiagnostics2D> Entries,
+        int RunCount, int BatchCount, int PlannedDrawingInvocationDrawCount);
+    public static class DrawingBatches2D
+    {
+        // Compile後・Prepare前。全countは計画予測のみ。実発行/GPU完了を示さない。
+        // scopeは一drawing invocationの全structured IR。raw/他componentは含まない。
+        // 未観測値は0と偽装せず、record snapshotでnullableとして扱う。
+        public static DrawingBatchDiagnostics2D Inspect<TContext, A, O>(CompiledPipelinePlan<TContext, A, O> compiled) where TContext : class;
+        // 最新の実record台帳の不変snapshot。送信/完了判定には使わない。
+        public static DrawingBatchRecordSnapshot2D Recorded(GraphicsPipelineBuilder frame);
+    }
+    public sealed record DrawingBatchRecordSnapshot2D(int? EmittedDrawingInvocationDrawCount,
+        int? PreparationDrawCount, int? ComputeDispatchCount, bool RecordingFinished);
+    // partial record/取消し時は未観測総数null。raw/他componentの命令は数えない。
+    public sealed record DrawingExpansionLimits2D(int MaximumCommands, int MaximumRanges,
+        int MaximumInvocations, int MaximumNodes, ulong MaximumArenaBytes, DrawingResourceLimits2D Resources,
+        int MaximumCommandKinds, int MaximumDecoderRoutes);
+    // 固定DAGとは別の明示的なbounded expansion宣言。routes/limitsを不変capture。
+    public sealed class DrawingPipelineDefinition2D<TContext> where TContext : class;
+    public static class DrawingPipelines
+    {
+        // 選択decoder範囲→任意typed IR→作者Stage群を構成。leafはspecialization。
+        public static DrawingPipelineDefinition2D<TContext> Compose<TContext>(
+            DrawingPipelineRoutes2D<TContext> routes, DrawingExpansionLimits2D limits)
+            where TContext : class;
+        // 同じregistryのdecoder出力へ任意BatchPlan/EmitBatchを明示接続する。
+        public static DrawingPipelineDefinition2D<TContext> Compose<TContext>(
+            DrawingPipelineRoutes2D<TContext> routes, DrawingExpansionLimits2D limits,
+            DrawingBatching2D<TContext> batching) where TContext : class;
+        // 専用admission/expansion compiler。通常Graph.Stageからの暗黙変換ではない。
+        // route factory/context/schemaと最大要求を検証。送信しない。
+        public static PipelineTemplate<TContext, DrawingInputBuffers2D, Device<ImageSchema>>
+            Build<TContext>(DrawingPipelineDefinition2D<TContext> definition,
+                PipelineBudget pipelineBudget)
+            where TContext : class;
+    }
+    // 不変sceneは全体ordinalとsnapshot identityを持つ。既存Canvas記録から切り出す追加型。
+    public sealed class DrawingSceneSnapshot2D;
+    // 実際の型定義は意味論metadataのみ。native ownerを持たない。
+    public sealed class DrawRequest2D : ICpuPipelineValue
+    {
+        public DrawingStateMetadata2D DrawingState { get; }
+        public IReadOnlyList<DrawingClipMetadata2D> ClipAncestry { get; }
+        // target/sample/color/ROIの正確な記述を保持する不変metadata。
+        public DrawingSampleTarget2D SampleTarget { get; }
+        public DrawingColorDescription2D Color { get; }
+        public ImageRegion RegionOfInterest { get; }
+        public int PainterOrder { get; }
+        public BackdropVersion? RequiredBackdropVersion { get; }
+    }
+    public sealed class DrawingStateMetadata2D : ICpuPipelineValue; // 数値と検証済indexだけ。
+    public sealed class DrawingClipMetadata2D : ICpuPipelineValue; // clip形状/状態の数値metadata。
+    public sealed class DrawingSampleTarget2D; // sample配置・座標写像・target identity。
+    public sealed class DrawingColorDescription2D; // format・色空間・alpha・精度。
+    public readonly record struct BackdropVersion; // frame/target/内容versionに束縛。defaultは無効。
+    // CPU metadataにはDevice/lease/ownerを再帰的に含めない。CpuViewsは不変数値arenaだけ。
+    // 親generationの使用権はCPU値に格納せず、producer依存とframe台帳で保持する。
+    public sealed record DrawingCommandMetadata2D<TCommand>(
+        DrawingCommandPayload2D<TCommand> Command, DrawingCpuInputs2D CpuViews,
+        DrawRequest2D Drawing, DrawingCommandSpan2D CommandSpan) : ICpuPipelineValue where TCommand : DrawingCommand2D;
+    // Image/Versionは双方あり、または双方なし。存在する全Device子を列挙する。
+    public readonly record struct DrawingBackdrop2D(Device<ImageSchema>? Image,
+        BackdropVersion? Version) : IPipelineBundle
+    { public void VisitChildren(IPipelineBundleVisitor visitor); }
+    // frame-local。Metadata/Resources/Backdropを列挙。全体はCPU Read不可。
+    public sealed record DrawingCommandPipelineRequest2D<TCommand>(
+        DrawingCommandMetadata2D<TCommand> Metadata, DrawingResourceInputs2D Resources,
+        DrawingBackdrop2D Backdrop)
+        : IPipelineBundle where TCommand : DrawingCommand2D
+    { public void VisitChildren(IPipelineBundleVisitor visitor); }
+    public static class DrawingCommandInputs2D
+    {
+        // 公開adapter。Graphics能力で宣言viewを借用し、検証後metadataだけを公開。
+        public static IStage<IGraphicsStageContext, DrawingCommandPipelineRequest2D<TCommand>,
+            DrawingCommandMetadata2D<TCommand>> Metadata<TCommand>() where TCommand : DrawingCommand2D;
+        // 背景をopaqueのまま公開し、snapshot copy producerへのread依存を継承する。
+        public static IStage<IGraphicsStageContext, DrawingCommandPipelineRequest2D<TCommand>,
+            DrawingBackdrop2D> Backdrop<TCommand>() where TCommand : DrawingCommand2D;
+    }
+    public static class DrawingCommandResources2D
+    {
+        // index参照を同frameのopaque producer依存へ接続する公開projection。
+        public static IStage<IGraphicsStageContext, DrawingCommandPipelineRequest2D<TCommand>,
+            DrawingResourceInputs2D> Resources<TCommand>() where TCommand : DrawingCommand2D;
+    }
+    // Drawing接続assemblyに置く。Planning/CoreからDrawing型を参照しない。
+    public static class DrawingResourceLookup2D
+    {
+        // mixed input lease全体からも同じ検証/producer継承を行う。ordinalとmemberを照合。
+        public static PlanImage Image<TSet, TCommand>(StagePreparationContext lifecycle,
+            GraphicsStageCapabilities graphics, ValueLease<DrawingDecoderInput2D<TSet>> input,
+            int originalOrdinal, DrawingCommandMember2D<TSet, TCommand> member,
+            DrawingImageReference2D reference) where TSet : class where TCommand : DrawingCommand2D;
+        public static PlanSampler Sampler<TSet, TCommand>(StagePreparationContext lifecycle,
+            GraphicsStageCapabilities graphics, ValueLease<DrawingDecoderInput2D<TSet>> input,
+            int originalOrdinal, DrawingCommandMember2D<TSet, TCommand> member,
+            DrawingSamplerReference2D reference) where TSet : class where TCommand : DrawingCommand2D;
+        // named payloadのrole付き参照。ImageSchemaの宣言だけを返す。
+        // 同invocationの正確なbinding authorityで両leaseを検証し、CPU Readは使わない。
+        // index/role/期待schema/input generation/opaque binding identityを照合。
+        // device/frame/version/producerを再検証し、依存を返却宣言へ継承する。
+        // 期限切れ・foreign lease・別入力のmetadata/resources・誤schemaは拒否。
+        // scope終了後と再入guard違反を拒否。確保は事前予約内、native準備/送信なし。
+        public static PlanImage Image<TCommand>(StagePreparationContext lifecycle,
+            GraphicsStageCapabilities graphics, ValueLease<DrawingResourceInputs2D> resources,
+            ValueLease<DrawingCommandMetadata2D<TCommand>> metadata, DrawingImageReference2D resourceIndex)
+            where TCommand : DrawingCommand2D;
+        // 同じ検証と依存継承。sampler roleだけを許可し、native samplerは公開しない。
+        public static PlanSampler Sampler<TCommand>(StagePreparationContext lifecycle,
+            GraphicsStageCapabilities graphics, ValueLease<DrawingResourceInputs2D> resources,
+            ValueLease<DrawingCommandMetadata2D<TCommand>> metadata, DrawingSamplerReference2D resourceIndex)
+            where TCommand : DrawingCommand2D;
+    }
+    public enum Composition2D { SourceOver, ReplaceWithBackdrop }
+    // batch共有bufferのcanonical resolved値。pixel座標/ordinal/premultiplied色を持つ。
+    // unresolved membership/sample値とは別schema。色/ROI/resolveはDrawRequestで照合。
+    public sealed class ResolvedDrawSchema : ISchema;
+    public sealed record ResolvedDrawContribution2D(Device<ResolvedDrawSchema> Values,
+        PlanRange Range, DrawRequest2D Drawing) : IPipelineBundle
+    {
+        // buffer全体のproducer依存を保持。foreign/範囲外/別ordinalをmerge前に拒否。
+        public void VisitChildren(IPipelineBundleVisitor visitor);
+    }
+    // Image/Contribution/Packetの正確に一つ。全opaque子を列挙。CPU Read不可。
+    public readonly record struct DrawingCommandResult2D(Device<ImageSchema>? Image,
+        ResolvedDrawContribution2D? Contribution, Composition2D Composition,
+        BackdropVersion? BackdropVersion, PreparedDrawPacket2D? Packet = null) : IPipelineBundle
+    { public void VisitChildren(IPipelineBundleVisitor visitor); }
+    // 値はregistryだけが発行する。default/foreign/stale keyを拒否する。
+    public readonly struct DrawingPipelineRoute2D<TContext, TCommand>
+        where TContext : class where TCommand : DrawingCommand2D;
+    public sealed class DrawingPipelineRoutesBuilder2D<TContext> where TContext : class
+    {
+        public DrawingPipelineRoutesBuilder2D(GraphicsDeviceSession session);
+        // mixed/whole-stream主API。正確なset identity/input/result/context/layoutを検証。
+        public DrawingDecoderRoute2D<TContext, TSet> RegisterDecoder<TSet>(
+            DrawingCommandSet2D<TSet> commands,
+            IPipelineTemplate<TContext, DrawingDecoderInput2D<TSet>, DrawingDecoderResult2D> template)
+            where TSet : class;
+        // 同じrouteを集合の複数型に結ぶ。token所属とrouteのset一致を照合。
+        public void SetDefault<TSet, TCommand>(DrawingCommandMember2D<TSet, TCommand> member,
+            DrawingDecoderRoute2D<TContext, TSet> route)
+            where TSet : class where TCommand : DrawingCommand2D;
+        // Run specializationを同じregistryへadopt。別default表を持たない。
+        public DrawingPipelineRoute2D<TContext, TCommand> RegisterRun<TCommand>(
+            DrawingBatchRoute2D<TContext, TCommand> run) where TCommand : DrawingCommand2D;
+        public DrawingPipelineRoute2D<TContext, TCommand> Register<TCommand>(
+            IPipelineTemplate<TContext, DrawingCommandPipelineRequest2D<TCommand>,
+                DrawingCommandResult2D> template) where TCommand : DrawingCommand2D;
+        // 同一command型の重複default、foreign keyを拒否する。
+        public void SetDefault<TCommand>(DrawingPipelineRoute2D<TContext, TCommand> route)
+            where TCommand : DrawingCommand2D;
+        // 以後builderを変更できない。不変registryはtemplateを借用し送信しない。
+        public DrawingPipelineRoutes2D<TContext> Freeze();
+    }
+    public sealed class DrawingPipelineRoutes2D<TContext> where TContext : class;
+    public sealed class DrawingPipelineOverrides2D<TContext> where TContext : class;
+    public sealed class DrawingPipelineOverrideBuilder2D<TContext> where TContext : class
+    {
+        public DrawingPipelineOverrideBuilder2D(DrawingSceneSnapshot2D scene,
+            DrawingPipelineRoutes2D<TContext> routes);
+        public void Set<TSet, TCommand>(int ordinal, DrawingCommandMember2D<TSet, TCommand> member,
+            DrawingDecoderRoute2D<TContext, TSet> route)
+            where TSet : class where TCommand : DrawingCommand2D;
+        // snapshot全体ordinalのactual型を照合。重複/範囲外/異registryは拒否する。
+        public void Set<TCommand>(int ordinal, DrawingPipelineRoute2D<TContext, TCommand> route)
+            where TCommand : DrawingCommand2D;
+        public DrawingPipelineOverrides2D<TContext> Freeze();
+    }
+    public sealed class Renderer2D<TContext> where TContext : class
+    {
+        // whole-input templateを借用。route選択を外側で実行しない。
+        public Renderer2D(GraphicsDeviceSession session,
+            IPipelineTemplate<TContext, DrawingInputBuffers2D, Device<ImageSchema>> drawingPipeline);
+        // 一つのtemplateへ入力をInvoke。内部Scan/Selectが全選択を部分宣言前に検証。
+        // contextsは同frame authority必須。失敗時は無効化しbindingをdrainまで保持。
+        public PlanImage Declare(GraphicsPipelineBuilder frame, DrawingInputBuffers2D inputs,
+            IPipelineContextFactory<TContext> contexts);
+        // 同frame targetをpreserveし、invocation-local bundle.Targetへ明示束縛する。
+        // 元の不変inputsを変更しない。既存Targetとの矛盾/foreign versionは拒否。
+        public PlanImage DeclareOnto(GraphicsPipelineBuilder frame, DrawingInputBuffers2D inputs,
+            IPipelineContextFactory<TContext> contexts, PlanImage target);
+    }
 }
~~~

### 過去の判断との関係

- **[GRAPHICS-0018](GRAPHICS-0018-2d-graphics-engine.md#決定)の「命令別interfaceとDI」「準備・記録・所有権と復旧」**
  - **変更**: 固定命令配送とrenderer固有の資源管理を型付き部品と共通scopeへ移す。
  - **維持**: CPU記録、painter順、形状・paint・clipの意味。
- **[GRAPHICS-0022](GRAPHICS-0022-2d-render-graph-layers.md#決定)の「Effectsを親RenderGraphの部分ビューとして渡す」「通常batchとgraph compositorの二つの接続」**
  - **変更**: layer効果を共通計画の意味論nodeへ記録し、実行経路を一本化する。
  - **維持**: layer/effect/opacity/clipの順序、背景の取得と置換。
- **[GRAPHICS-0032](GRAPHICS-0032-drawing2d-shared-argument-tables.md#決定)**: pass全体固定の容量とRecord時materializeを宣言済draw/dispatchとepoch Prepareへ移す。不可分実行の容量、元順、間接参照coherenceとGPU完了までの保持は維持する。

## 検討した代替案

- 必ず同型runへ分けて後段emitterだけを共有する: 種類横断のgeometry/coverage/paint処理を一回のStageへ渡せない。担当command集合と選択routeを範囲境界にする。
- type別global sortまたはleaf発行後の画像だけをbatch化する: 前者はpainter順を壊し、後者は異種命令の一Draw発行を実現しない。元ordinalのdeferred packetと供給済familyを選ぶ。
- Renderer外側でcommandごとに独立Pipelineを実行する: 配送は単純だがscope解析・有限展開・順序・provenanceを一runで検査できない。
- CPU入力へraw commandやnative handleを残す: コピーは減るがopaque値検証を迂回する。数値metadataとrole付きindexへ分離する。

## 結果と影響

作者はcommand型を越えて任意typed IRと後続Stageを構成できる。旧Renderer constructor・Prepare/Record、PreparedDraw/PreparedDrawingPassesとcallback効果接続は利用側も変更し、互換facade・旧executor・暗黙fallbackを残さない。ImageEffectGraphは不変意味論DAGでありownerや実行器ではない。ImageEffectSubgraph、EffectImage、AppendEffectsWithContext/AppendEffectWithContextと旧RenderGraphContextのGPU参照取得はPlanImageと共通宣言へ移し、全Renderer2D constructorと旧overloadも利用側ごと置換する。

- **decoderの受入条件**: Rect,Path,Rectの同一route・互換scope/dependency/capacityでRectPathStageが一回だけR,P,Rを受けること、Path overrideで三回元順に分かれること、同型別routeはsplit・異型同routeはtype分割なしを確認する。共通emitterだけの共有では合格にしない。member tokenのnonmember/foreign/stale/重複、欠けたdefault/route、IR schema/layoutとcontext不一致を部分compile前に拒否する。CPU/GPU decoder・whole-stream・単command adapterが同一registryとvisitorを通り、snapshot/registry更新でcacheを失効することを確認する。
- **背景入力の受入条件**: parent背景copy→route read→ReplaceWithBackdropの依存とversion一致、背景欠落・foreign frame・stale versionの拒否、metadata projection後だけCPU geometryが読めること、request/背景bundleへのgeneric CPU Read拒否と全Device子の列挙を確認する。
- **正規化の受入条件**: DrawImageのview/sampler、coverage mask、distance field、再帰paint DAG、clip paint、mesh paint、画像付き拡張clip/maskをobject-backed/packedの両方で検証する。CPU projectionにnative owner・raw Command参照がなく、image/samplerのrole別indexが全てopaque子と独立leaseへ対応すること、誤role/別binding/期限切れsamplerを拒否することを確認する。
- **入力bundleと展開の受入条件**: object-backed/packedの双方でarenaの型・bounds・overflow・空range・schema/version・参照indexとordinal対応を検証する。Payload専用projectionの同型出力、誤command型/foreign generationの拒否、typed image lookupの整数index対応・role/schema/opaque binding identity照合・producer継承を確認する。同じDrawing Pipelineを異なるcommand数/配置/overrideへ再利用し、同runの有限invocationだけをfreeze前に作ること、全分岐のGPU/drain終了まで親generationが生存することを確認する。外側のroute選択や独立runの再帰接続で代用しない。
- **2D経路の受入条件**: 三種類以上の異種commandと同型二経路を混在させ、既定と個別overrideの双方で元のpainter順を保つ。command入力型/context能力不一致のコンパイル失敗、ordinal/actual型不一致、default・foreign・stale key、別snapshot/registry/世代、重複とmissing routeの部分宣言前の拒否を確認する。templateを複数command・複数frameで再利用し、新registry/route変更でretained cacheがmissすること、backdrop mode/version不整合とunresolved出力を拒否することも検証する。
- **batchの受入条件**: 65/1000 commandsのrunが十分予算でgeneric bundle64に阻まれず受理され、directory全entryのordinal/resource/backdrop producer照合と親lease保持を確認する。symbolic packet/既知payload producerからfreeze前に全recipeが構築でき、Prepareが同scope leaseだけを埋めること、foreign payload/未予約producer/二重Draw宣言を拒否することを確認する。Inspectの全数値は計画予測、Recordedは別の実発行snapshot、未観測はnullでありGPU完了ではないことを確認する。 A,A,Aが一run/一preparer、互換A,B,Aがordinal順の一physical Draw、不互換A,B,AがA/B/Aのvisible ordered entriesとなる。空/1/large、capacity N/N+1と不可分超過、同型でもblend/color/target/generation/sample差、per-record clip可否、texture/sampler変更とnative binding capを検証する。連続write-lineageは一entryになり、外部readerのある中間versionは保持する。group opacity/backdrop/mask/barrier、重なり半coverageのalpha 0.75も確認する。65画像のdirectory受理と一Drawのnative binding容量は別に検証する。unknown family/ABI、stale/closed/foreign plan、未対応backend/orderingを最初のGPU仕事前に拒否し、準備Draw/dispatchとemission Draw、当該drawing invocation総Draw数を区別する。実命令発行数と別のrecord snapshotを照合し、cancel/drain時の全owner保持も検証する。
- **画素の受入条件**: 二つの半coverage描画のalpha 0.75、shape/clip相関、group opacity、mask、色補間差、blur halo、backdrop置換、地図の順序・継ぎ目を独立期待値で検証する。
- **CPU viewとdirectoryの受入条件**: named CPU viewと拡張typed codecがobject-backed/packedで同じschema/type/generation/range/unit/overflow/zero-range検証を通る。65枚を65予算で受理し64予算で登録前拒否、zero-entry・stale token・closure欠損と一般bundle Device65の拒否を確認する。
- **構造と効果の受入条件**: 2D→effect→composite→3D/postprocessが共通宣言へ見え、共通Analyze/Lowerを使い、dead producerにallocation/table/uploadが生じないことを確認する。
- **検証の分離**: CPU構造・型・所有権、native統合、GPU画素、Browser/AOTは別に確認する。文書だけで実装成立・画素一致・速度改善を認定しない。backend/family/ordering proofと有限予算を明示し、未対応を黙って別方式へ変えない。
