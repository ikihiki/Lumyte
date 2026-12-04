# ADR-GRAPHICS-0073: 2Dの準備と描画を型付きパイプラインへ統合する

- 状態: 採用
- 日付: 2026-12-04
- 基準コミット: `ebbae542bdffd077b2844b00e21f8e636595ce6f`
- 変更関係: 一部変更
- 変更元: [GRAPHICS-0022の準備と実行](GRAPHICS-0022-2d-render-graph-layers.md#記録準備実行の三段階)
- 変更対象: 組込み2D描画の準備、親グラフへの展開、実行ごとの資源保持
- 継続する判断: レイヤーと背景効果の合成規則、直接描画と既存拡張の接続

## 背景

2D描画の利用者は非同期で準備した資源を、描画とGPUの使用終了まで保持する。基準時点では準備と描画の呼び出しが分かれ、部品ごとの準備を同じ実行へ組み込みにくい。再利用する定義に準備済み資源を保存すると、別のフレームへ持ち越してしまう。

比較元は基準コミットの以下の実装である。

- `src/Graphics/Lumyte.Graphics.Drawing2D.RenderGraph/Drawing2DRenderGraphExtensions.cs`の`Append2D`は`RenderGraphRenderer2D.AppendAsync`を呼び、準備後に親グラフへ描画を追加する。
- `src/Graphics/Lumyte.Graphics.Pipelines/GraphicsPipelineTemplateBuilder.cs`は資源、パス、依存を命令的に宣言する公開メソッドを持つ。
- `src/Graphics/Lumyte.Graphics.Pipelines/GraphicsPipelineBuilder.cs`も資源の作成、取り込み、パス追加を公開する。
- `src/Graphics/Lumyte.Graphics.RenderGraph/RenderGraph.cs`は共通テンプレートを使うRenderGraphのアダプターである。

[GRAPHICS-0072の決定](GRAPHICS-0072-image-effect-pipelines.md#決定)に従い、資源管理と画像効果には共通のGraphicsテンプレートを使う。

## 決定

Graphicsの作者APIを`Stage`、`StageAsync`、`SubPipeline`へ統一する。2Dの部品は同じコンパイル済み実行の中で非同期準備から同期描画へ接続し、資源の構造と依存をGraphics固有のメタデータとして保持する。RenderGraphの命令的な宣言は専用アダプターに残し、パイプライン作者のAPIとは分離する。

### 利用者の変更前・変更後

変更前は`Append2D`で準備を終えてから描画を記録する。以下は基準時点のAPIで、レンダラーと親グラフの生成を省略している。

```csharp
using PreparedDrawingPasses2D prepared = await parent.Append2D(renderer);
using CompiledGraphicsPipeline plan = parent.Compile();
plan.Record(commands);
// 呼び出し側がFinish、Submit、GPU完了待ちを行う。
// commands、plan、preparedの順に解放する。
```

変更後の以下のコードは本ADRで定める提案APIである。`Compile`へ元のDrawListを渡し、凍結された契約に従う型付きのフレーム入力を通常の`Invoke`へ渡す。入力画像を使わない正常終了例とし、描画リスト、デバイス、描画先とその初期状態の生成は省略する。

```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;

using var drawing = DrawingPipelineTemplate2D.Compile(list,
    targetInfo, device.Caps);
using var resources = new DrawingPipelineResources2D(device);
var frame = new DrawingFrameInput2D(
    new DrawingTextureInput2D(targetTexture, initialState, initialScope),
    [], resources, effectShaders: null);
using var parent = new GraphicsPipelineBuilder(device);
parent.Invoke(drawing.Template, frame);
using CompiledGraphicsPipeline plan = parent.Compile();
using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
await plan.RecordAsync(commands, cancellationToken);
commands.Finish();
using IGraphicsSubmission submission = device.Queue.Submit([commands]);
await submission.WaitAsync();
// 実完了後、submission、commands、plan、parent、resources、drawingの順に解放する。
// targetTextureの外側の所有者も実完了まで保持する。
```

`RecordAsync`は準備と記録を同じ実行で行うが、送信は行わない。入力の取得方法、資源の出所、記述子、初期状態と同期範囲は`GraphicsStageContract`に定義する。実行時に別の資源表や引数表を渡す経路は設けない。

### 定義と実行ごとの入力を分ける

`DrawingPipelineTemplate2D.Compile`は描画配列と静的な資源スキーマをコピーする。スキーマは資源の種類、寸法、ビュー、範囲、シェーダー引数のABIを表す。元のDrawList、画像ビュー、ネイティブ所有者、準備コンテキストは再利用する定義に保存しない。

契約は型付きフィールドの取得関数と不変のメタデータを保持する。スキーマと各宣言のリストは予算検査後にコピーして凍結し、別の実行値を契約へ保存しない。実際のネイティブ資源とサービスはフレーム入力の値として借用する。`DrawingPipelineResources2D`とnullableな`EffectShaders`も契約に含め、別のパラメーター経路へ分けない。

画像の順序は`inputDiscovered`で呼び出し側へ通知する。以下は入力画像を使う例で、ビューの外側の所有者と今回の画像を対応付ける処理は省略する。

```csharp
var views = new List<IGraphicsTextureView>();
using var drawing = DrawingPipelineTemplate2D.Compile(list, targetInfo,
    device.Caps, inputDiscovered: (_, view) => views.Add(view));
var frame = new DrawingFrameInput2D(targetInput,
    frameImages, resources, effectShaders: null);
parent.Invoke(drawing.Template, frame);
// frameImagesは通知と同じ順序のDrawingTextureInput2Dのリストである。
```

組込み契約は画像の数を固定し、各要素に有限個の資源フィールドを割り当てる。`Invoke`は数を確認してから取得関数を各フィールド一度だけ評価し、実体、初期状態、同期範囲を実行側へ保存する。記述子とABI、状態、範囲、取得した実体の同一性による別名を検査し、最終カリングと準備の前に不整合を拒否する。

一般の型付き入力を自動で深くコピーする保証はない。スカラーやサービスのフィールドには必要に応じて明示的なコピー関数を指定する。指定しない値、ネイティブ所有者と未コピーの配列は借用であり、呼び出し側は取得中に変更せず、GPU使用終了まで必要な所有者を保持する。

同じテンプレートを別の入力で再利用しても、取得した値と準備状態は混ざらない。描画内容や資源スキーマを変える場合は再コンパイルする。デバイス識別子を公開しない資源もあるため、一般の資源が同じデバイスに属すること、外部操作との直列化と寿命は呼び出し側の責務とする。

### 部品を同じ作者APIで接続する

部品の接続には`GraphicsValue<T>`を使う。この値は処理結果の依存を表し、ホスト側から結果を取り出す機能を持たない。別の定義の値や既定値は構築時に拒否する。

以下は入力画像を使わない2D部品の構成例である。`DrawingStages.Contract`はDrawListを構築中だけ借用し、配列をコピーして通常の型付き契約を作る。独立した解析オブジェクトや、その寿命を管理するAPIは設けない。

```csharp
var pipeline = new GraphicsPipelineTemplateBuilder();
var contract = DrawingStages.Contract(list, targetInfo, device.Caps);
var input = pipeline.Input(contract);
var target = DrawingStages.Target(input);
var prepared = pipeline.SubPipeline("prepare", input, child =>
{
    var geometry = child.Stage("geometry", child.Input,
        DrawingStages.BuildGeometry);
    var referenced = child.Stage("references", geometry,
        DrawingStages.ResolveReferences);
    return child.StageAsync("upload-data", referenced,
        DrawingStages.PrepareUploadAsync);
});
var output = pipeline.Stage("draw", prepared, DrawingStages.Draw2D(target));
using var template = pipeline.Compile(contract, output);
// parent.Invoke(template, frame)へDrawingFrameInput2Dを渡す。
```

`Input(contract)`はネイティブ入力の契約から論理的な入力辺を作る。`DrawingStages.Target`は公開された`GraphicsValue<DrawInput>.Shape`を照合し、組込みの描画先フィールドだけを`Resource`で投影する。実体は返さず、別スキーマの入力は拒否する。コピーした描画内容は不変のCPUデータとして契約に属し、今回の資源と新しい部品状態は入力の投影から得る。

`BuildGeometry`などは裸のデリゲートではなく、入力スキーマから閉じた部品定義を作るファクトリーである。構築時に一度だけ実行し、メタデータを確定する。`Draw2D(target)`は出力の出所に`GraphicsResourceSource.Logical(target)`を宣言し、描画先の依存を持つ同期記録部品を返す。

`DrawInput`、`GeometryDraw`、`ReferencedDraw`、`PreparedDraw`は今回の入力と部品データを表す。図形、塗り、クリップ、画像、マスク、転送データの各部品を同じ方式で分ける。準備済みのネイティブ所有者を再利用する定義へ閉じ込めない。

### 外部部品作者が資源の構造を宣言する

一般の`Func<T, TResult>`からGPU資源の出所や読み書きは推測しない。外部作者は入力と出力の`GraphicsShape<T>`、資源の出所、アクセス、観測可能な副作用を持つ`GraphicsStageContract<T, TResult>`を必ず渡す。裸の関数だけを受け取るGraphics用`Stage`は設けない。

スキーマはフィールドの型と所属を検査する。入力根のネイティブ資源には専用フィールドを使い、通常の部品の資源フィールドは静的記述子と論理資源のアクセサーで構成する。出力の各フィールドは入力からの引き継ぎか、静的記述子による新規確保のどちらかを宣言する。新規確保は出力メタデータであり、ビルダー上で資源を作る操作ではない。

以下は外部作者が画像の取得方法と、論理画像を引き継ぐCPU部品を定義する例である。`pipeline`は新しいビルダーとし、画像の記述子と実体の生成は省略する。入力の取得は契約の投影だけが行い、部品本体には論理画像を渡す。

```csharp
var descriptor = GraphicsResourceDescriptor.Texture(description);
var native = new GraphicsNativeResourceField<ImageFrame, IGraphicsTexture>(
    "image", descriptor, x => x.Image,
    x => new GraphicsResourceInitialState(x.State, x.Scope));
var factor = new GraphicsInputField<ImageFrame, float>("factor", x => x.Multiplier);
var logical = new GraphicsResourceField<ImageInput, IGraphicsTexture>(
    "image", descriptor, x => x.Image);
var result = new GraphicsResourceField<ImagePayload, IGraphicsTexture>(
    "image", descriptor, x => x.Image);
var inputShape = new GraphicsShape<ImageInput>([logical]);
var inputContract = new GraphicsStageContract<ImageFrame, ImageInput>(
    new GraphicsShape<ImageFrame>([native, factor]), inputShape,
    [new GraphicsResourceOrigin(logical, GraphicsResourceSource.Field(native))], [],
    GraphicsStageEffects.None,
    inputProjection: x => new ImageInput(x.Resource(native), x.Value(factor)));
var componentContract = new GraphicsStageContract<ImageInput, ImagePayload>(
    inputShape, new GraphicsShape<ImagePayload>([result]),
    [new GraphicsResourceOrigin(result, GraphicsResourceSource.Field(logical))], [],
    GraphicsStageEffects.None);
var component = new GraphicsCpuStage<ImageInput, ImagePayload>(componentContract,
    (_, x) => new ImagePayload(x.Image, x.Multiplier * 2));
var value = pipeline.Input(inputContract);
var adjusted = pipeline.Stage("adjust", value, component);
using var template = pipeline.Compile(inputContract, adjusted);
parent.Invoke(template, new ImageFrame(frameTexture, initialState, initialScope, 0.5f));

sealed record ImageFrame(IGraphicsTexture Image, TextureState State,
    BarrierScope Scope, float Multiplier);
sealed record ImageInput(GraphicsResourceValue<IGraphicsTexture> Image, float Multiplier);
sealed record ImagePayload(GraphicsResourceValue<IGraphicsTexture> Image, float Multiplier);
```

`GraphicsNativeResourceField`は静的記述子と実行時の取得関数を持つ。初期状態の取得関数も一度だけ評価し、バッファでは`TextureState.Undefined`と初期同期範囲を使う。`GraphicsInputField`は通常のCPUデータや借用サービスの取得方法を定義する。

契約の`inputProjection`は取得済みの値から論理入力を作る。`GraphicsInputProjection.Resource`は検査済みの論理資源だけを返し、元の入力オブジェクトやネイティブ資源を公開しない。外部部品の作者も同じ公開コンストラクターで画像、バッファ、シェーダーデータの入力を宣言できる。

`Input`に渡す契約の資源出力は、宣言したネイティブ入力フィールドからの投影に限る。資源の新規確保や観測可能な作用は通常の部品へ宣言する。

入力契約の投影は値の取得と論理化だけを行い、シェーダー生成、マップ、転送データのパッキングや所有資源の確保を行わない。これらの準備は引き続きコンパイル済み実行のCPU部品で行う。取得関数、コピー関数と事前検査は純粋な処理とし、作者は外側の可変なビューや所有者を捕捉しない。

`validateInput`は取得前に一度だけ呼び、配列の個数などを検査する。取得関数と初期状態の関数を各一度、指定されたコピー関数も一度評価してから投影し、出力フィールドの出所を照合する。この事前検査で失敗した入力は挿入先を変更せず、追加を始めた後の失敗は挿入先を封鎖する。

`Stage`は入力スキーマを照合し、出力スロットの引き継ぎを固定する。入力フィールドも静的記述子を持ち、契約が投影する資源はその記述子へ一致させる。`SubPipeline`も子入力へ同じ対応を写し、出力の出所と子境界の完了依存を親へ返す。接続後に出所を失う不透明な値へ変換しない。

一時画像を出力する部品は、上記の出所を以下のメタデータへ置き換える。出力値の生成時は`context.Output(result)`を使う。確保の有無は実行前のカリングで決める。

```csharp
var allocation = new GraphicsResourceOrigin(result,
    GraphicsResourceSource.Allocation(GraphicsResourceDescriptor.Texture(description)));
// 出力スキーマと[allocation]でcontractを構築する。
// 部品本体はnew ImagePayload(context.Output(result), multiplier)を返す。
```

資源フィールドの所属は契約の入力または出力スキーマで決まり、出所が入力と出力を混同する場合は構築時に拒否する。実行時も返却値の論理資源が宣言した出所と一致するか検査し、一致しなければ後続処理を開始しない。構築時に閉じない個数や寸法、未宣言の出力を持つ契約は準備前に拒否する。返却値の違反は実行時の検査であり、任意の本体の挙動まで準備前に証明するものではない。

GPUアクセスは`GraphicsResourceAccess`という不変のレコードで宣言する。入力フィールドの実体は契約に従って取得した値へ結び付け、最終カリングと同期計画の前に確定する。フィールド、読み書き種別、状態、同期範囲、部分範囲、全上書きの約束を持たせる。型付きバッファ、シェーダー引数、画像ビューにも同じ検査を適用する。

例えば描画部品の描画先には、次のメタデータを持たせる。`targetField`はその部品の出力スキーマにある画像フィールドとする。

```csharp
var attachment = new GraphicsResourceAccess(targetField,
    GraphicsAccessKind.ReadWrite, TextureState.ColorAttachment,
    attachmentScope, GraphicsResourceRange.Whole, discard: false);
// 読み書きのscope、LoadOp、画像のusageが一致しない定義はCompileで拒否する。
```

描画先が消去されても、部分描画だけなら全上書きを宣言しない。部分範囲は検査するが、画像の競合判定は既存どおり実体全体で保守的に扱う。生成されたシェーダー引数が参照する資源も、パッキングより前に同じ対応表へ列挙する。

フレーム入力自体はネイティブフィールドを含むため、任意のC#コードからのアクセスを型で禁止したとは扱わない。作者は渡されたコンテキストと宣言済み資源だけを使い、外側のネイティブ資源やコマンドバッファを捕捉しない。スキーマを確定できないカスタム方式は、この経路へ受け入れず互換アダプターに残す。

### 準備と同期記録の能力を分ける

準備から転送命令と描画命令への遷移もデータ依存に含め、準備の失敗後に記録を始めない。完了フックは同期の境界処理に限り、GPUの完了待ちを埋め込まない。

`GraphicsCpuStageContext`は宣言済みの引数、記述子、固定シェーダー参照、Uploadメモリへの書込みと所有権を扱い、ネイティブ資源やコマンドバッファを解決するAPIは公開しない。`GraphicsRecordingStageContext`は検査済み資源を解決し、同期記録を行う。非同期本体はCPU部品だけが持ち、同期Commandの本体で待機したり同期的にブロックしたりしない。

2Dの資源サービスと外部シェーダーは、入力契約のCPUフィールドとして宣言し、論理入力へ借用する。型付きサービスが内部に持つ資源まで静的に証明する保証はなく、作者はサービスや取得関数で宣言を迂回しない。描画内容を表す不変データだけを定義へ保存し、実際の所有者は今回の入力から受け取る。

コンパイル結果は以下の境界を持つ。

```text
DrawListから静的な資源スキーマと部品の接続を固定
  → 型付きGraphicsPipelineTemplateを通常のInvokeへ渡す
  → 全挿入のメタデータを展開し、最終カリングと同期を決定
  → CompiledPipelinePlan<RecordingEnvironment>
      ├─ 準備の子境界
      │    必要な宣言資源を確保 → 図形、塗り、クリップの準備
      │    → 固定シェーダー参照の確定 → 非同期の転送データ作成
      └─ 描画の子境界
           転送命令 → 順序付き描画命令 → 出力の同期命令
```

`RecordingEnvironment`と子の状態は実行ごとに作る。中立計画の既存の開始、終了、依存と完了待ちを使い、別のスケジューラーは追加しない。子境界自体はExecutionへのCommand投入を意味しない。子がスキップされた場合は本体と資源確保を行わず、失敗やキャンセルでは開始済みの子だけを完了まで待つ。後続の描画は準備の成功と子境界の完了を両方必要とする。

固定シェーダー参照は`ResolveReferences`の型付き出力へ含める。`PrepareUploadAsync`は`ReferencedDraw`を入力に要求するため、参照確定が成功するまでパッキングを始めない。参照確定の部品には資源とABIのメタデータがあり、実行中に宣言を増やさない。

先の部品例では`geometry`を直接`PrepareUploadAsync`へ渡せない。型と接続の検査で順序を固定するので、後から順序フラグを指定する必要はない。ネイティブのシェーダー、固定参照とバッチは今回の環境で生成し、再利用する定義へ戻さない。

CPUの値依存とGPU資源の依存は区別する。`GraphicsValue<T>.Resource(field)`はスキーマのフィールドから論理資源だけを投影する。例えば出力に確保した一時画像を、次の`Draw2D`の描画先へ渡せる。

GPU部品の出力は資源の未来の内容を表し、後続CPU部品は論理参照を受け渡せるが、その内容を読み出せない。CPUコンテキストはネイティブ資源を返さず、GPU上の書込みをホスト上のデータ生成と取り違えない。ホスト読戻しは送信と実完了待ちを必要とする別操作であり、この単一キューの記録APIが自動で実行するものではない。

同期の`Record`は同期定義に残し、非同期定義では消費前に拒否する。同じ計画を`RecordAsync`で開始できる。

```csharp
try { plan.Record(commands); }
catch (InvalidOperationException) { /* 非同期定義は未消費のまま。 */ }
await plan.RecordAsync(commands, cancellationToken);
```

### 準備部品が転送用メモリへ書き込む

非同期CPU部品は`WriteUploadAsync`と`WriteShaderDataUploadAsync`で、宣言済みのUploadメモリへ書き込む。両APIは`ReadOnlyMemory<T>`とキャンセル要求を受け取り、マップした領域やネイティブバッファは返さない。GPUへのコピー命令は後続の同期記録部品に残す。

以下は外部作者が4要素の転送用バッファを作る部品である。`pipeline`は新しいビルダーとし、記録側への接続は省略する。出力の個数とメモリ種別は構築時に固定する。

```csharp
var uploadDescriptor = GraphicsResourceDescriptor.Buffer(new BufferDesc<uint>
{
    Count = 4, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload,
});
var uploadField = new GraphicsResourceField<UploadedValues, IGraphicsBuffer<uint>>(
    "upload", uploadDescriptor, x => x.Buffer);
var sourceShape = new GraphicsShape<UploadValues>([]);
var destinationShape = new GraphicsShape<UploadedValues>([uploadField]);
var uploadContract = new GraphicsStageContract<UploadValues, UploadedValues>(
    sourceShape, destinationShape,
    [new GraphicsResourceOrigin(uploadField,
        GraphicsResourceSource.Allocation(uploadDescriptor))],
    [new GraphicsResourceAccess(uploadField, GraphicsAccessKind.Write,
        TextureState.Undefined,
        new BarrierScope(PipelineStage.Host, ResourceAccess.HostWrite),
        new GraphicsResourceRange(0, 4), discard: true)],
    GraphicsStageEffects.None);
var upload = new GraphicsAsyncCpuStage<UploadValues, UploadedValues>(
    uploadContract, async (context, value, token) =>
    {
        if (value.Values.Length != 4) throw new ArgumentException("Four values required.");
        var buffer = context.Output(uploadField);
        await context.WriteUploadAsync(buffer, 0, value.Values, token);
        return new UploadedValues(buffer);
    });
var valuesField = new GraphicsInputField<UploadValues, ReadOnlyMemory<uint>>(
    "values", x => x.Values, x => new ReadOnlyMemory<uint>(x.ToArray()));
var frameContract = new GraphicsStageContract<UploadValues, UploadValues>(
    new GraphicsShape<UploadValues>([valuesField]), sourceShape, [], [],
    GraphicsStageEffects.None,
    inputProjection: x => new UploadValues(x.Value(valuesField)),
    validateInput: x =>
    {
        if (x.Values.Length != 4) throw new ArgumentException("Four values required.");
    });
var source = pipeline.Input(frameContract);
var uploaded = pipeline.StageAsync("upload", source, upload);
using var template = pipeline.Compile(frameContract, uploaded);
parent.Invoke(template, new UploadValues(new uint[] { 1, 2, 3, 4 }));
// GPUコピー部品はuploadedの資源をCopyReadとして宣言する。

sealed record UploadValues(ReadOnlyMemory<uint> Values);
sealed record UploadedValues(GraphicsResourceValue<IGraphicsBuffer<uint>> Buffer);
```

書込みAPIは有効な実行と部品の所属、Uploadメモリ、HostWrite宣言、要素範囲、現在の実行で利用中でないことを検査する。外部の送信までは検知できないため、借用したUploadメモリがGPU使用中でないことも呼び出し側が保証する。個数とバイト数はオーバーフローを検査し、シェーダーデータではABIと転送メタデータも照合する。AutomaticメモリやReadbackメモリへの書込み、範囲外、未宣言の書込みはマップ前に拒否する。

内部で既存の`MapAsync`と転送処理を使い、成功したマップは`finally`でアンマップする。生のバッファは型付き範囲へコピーし、シェーダーデータは既存の`IShaderArguments`の転送処理を使う。呼び出し側は返された処理が終了するまで入力メモリを変更しない。

マップ要求を開始した後はキャンセル要求だけでネイティブ処理を放置しない。開始済み要求の終了を待ち、マップ状態を回収してから部品を終える。部分的な書込みやアンマップの失敗でも所有者を残し、元の失敗と後始末の失敗を保持して解放を再試行する。

### 既存の不透明なGPU参照を使ってパッキングする

参照には既存の`IGpuRef<T>`を使う。画像は`IGpuRef<IGraphicsTextureView>`、バッファとシェーダーデータは`IGpuRef<T要素>`、サンプラーは`IGpuRef<IGraphicsSampler>`を返す。生成された`IShaderArguments`のフィールドへそのまま渡せる型とし、別の公開参照モデルを作らない。

部品契約の`references`へ画像ビュー、バッファの要素範囲、シェーダーデータの範囲を静的に列挙する。サンプラーは不変の`SamplerDesc`をリストに入れ、必要な実行だけで生成する。参照の宣言は資源の出所と使用部品への依存も持ち、GPUアクセスの状態と同期範囲は別途`accesses`で宣言する。

以下は契約に渡す参照リストと、その契約を持つ非同期部品本体の抜粋である。`imageField`と`argumentsField`は、それぞれ画像の入力フィールドとUpload用シェーダーデータの出力フィールドとする。記述子、出所とHostWrite宣言の構築は前節と同じとし、シェーダーデータの記述子には`SampleArguments`用の`ShaderArtifact`を渡す。

```csharp
var view = new TextureViewDesc { MipLevelCount = 1, ArrayLayerCount = 1 };
var sampler = new SamplerDesc
{
    AddressU = AddressMode.ClampToEdge, AddressV = AddressMode.ClampToEdge,
};
GraphicsReferenceRequirement[] references =
[
    GraphicsReferenceRequirement.Texture(imageField, view),
    GraphicsReferenceRequirement.Sampler(sampler),
];
// 上のreferencesをGraphicsStageContractのreferences引数へ渡す。
// 以下はそのStageAsync本体。imageは入力の論理画像とする。
var sampled = context.TextureReference(image, view);
var sampling = context.SamplerReference(sampler);
ReadOnlyMemory<SampleArguments> values = new SampleArguments[]
{
    new(sampled, sampling),
};
var arguments = context.Output(argumentsField);
await context.WriteShaderDataUploadAsync(arguments, 0, values, token);
// 戻り値にはargumentsの論理資源を渡す。CPUへGPU内容は読み出さない。
```

ここで使う転送型は既存のインターフェイスだけで定義できる。次の小さな例は生成コードの代わりに同じ書込み契約を直接示す。

```csharp
readonly record struct SampleArguments(IGpuRef<IGraphicsTextureView> Image,
    IGpuRef<IGraphicsSampler> Sampler) : IShaderArguments
{
    public static string ShaderTypeName => "SampleArguments";
    public static int TransferSize => 32;
    public static int ReferenceCount => 2;
    public void Write<TWriter>(ref TWriter writer)
        where TWriter : IShaderValueWriter, allows ref struct
    {
        writer.WriteReference(Image);
        writer.WriteReference(Sampler);
    }
}
```

参照APIは登録と参照確定が成功してから使える。今回の実行、部品の契約、ビュー、要素型と範囲が一致する登録だけを返し、見つからない資源をその場で追加しない。サンプラーも宣言した記述子との一致を検査する。

`WriteShaderDataUploadAsync`は渡された参照の登録元、所有者とABIを照合する。別の実行の参照や、宣言していない参照を含むデータは転送前に拒否する。登録、参照確定、パッキングの順序を同じ実行に保ち、パッキングから新しい宣言を隠れて追加しない。

### カリングと部分構築の資源を管理する

`Compile(contract, output)`は入力契約と返す値を固定するが、それだけで全挿入を観測可能にはしない。`Invoke`の`GraphicsOutputSelection.All`は返却値をルートに選び、`None`は選ばない。外部資源への書き込み、エクスポート、副作用を宣言したCPU部品は、返却値を選ばなくてもルートとして残す。

入力の取得と明示的なコピーは挿入時の検査であり、カリングされた部品本体の実行とは区別する。CPU部品の観測可能な作用は`GraphicsStageEffects.Observable`で宣言する。`None`は不要なら実行しない純粋な部品であり、ログや外部状態の更新を隠してよい指定ではない。グラフ用の`KeepAlive`をパイプラインのメソッドとして公開しない。

以下は出力を選ばない例である。定義の描画先は出力スキーマが確保する一時資源とし、外部画像への書き込み、エクスポート、観測可能なCPU作用を持たないものとする。

```csharp
parent.Invoke(template, frame,
    outputs: GraphicsOutputSelection.None);
using var plan = parent.Compile();
await plan.RecordAsync(commands);
// 必要な別出力もなければ、準備、シェーダー生成、転送、GPU一時確保を行わない。
```

途中の部品が返した`IDisposable`も実行の所有者が直ちに保持する。後続の失敗や実行停止で解放対象から外さない。同じ所有者が複数の部品を通る場合は参照同一性で一度だけ登録し、二重解放しない。返す前に部分資源を確保する場合は、次の失敗点より前に`Own`へ渡す。

```csharp
// StageAsyncの本体。resourceFactoryとInitializeAsyncは部品作者が用意する。
var resource = resourceFactory.Create();
context.Own(resource);
await InitializeAsync(resource, token);
// InitializeAsyncが失敗しても、resourceの所有者は実行側に残る。
```

この所有権移譲は未宣言GPU資源の生成を許可しない。部品の戻り値や部分所有者が間接的にGPU資源を持つ場合も、資源のスキーマは構築時に必要である。コンテキストは部品の実行中だけ有効とし、保存を禁止する。

### キャンセルと資源の解放

キャンセル要求は未開始処理を抑止し、開始済み処理の終了まで待つ。最初の失敗を保持し、既存の開始許可の境界に従って未開始の子本体を実行しない。例外型だけではキャンセルと判断せず、失敗状態の`OperationCanceledException`は元の失敗として保持する。解放の失敗を併発しない限り、元例外のインスタンスを包み直さずに伝える。

以下はキャンセル要求と失敗後の破棄順序を示す。planとcommandsの参照は外側の所有者が保持し、この例ではusingで自動解放しない。解放に失敗した場合の再試行処理は省略している。

```csharp
using var cancellation = new CancellationTokenSource();
try
{
    // 別の操作がcancellation.Cancel()を呼ぶことがある。
    await plan.RecordAsync(commands, cancellation.Token);
}
catch (Exception recordError)
{
    try
    {
        commands.Dispose();
        plan.Dispose();
    }
    catch (Exception cleanupError)
    {
        // 外側の所有者は両参照を保持し、失敗した解放を再試行する。
        throw new AggregateException(recordError, cleanupError);
    }

    throw;
}
```

準備中の計画と挿入済みインスタンスは解放を拒否する。記録の失敗やキャンセルが返った後、呼び出し側は先にcommandsを破棄する。解放が失敗した資源は所有者に残り、次のDisposeで再試行できる。

GPUへの送信後は実完了か、バックエンドが使用終了を確認するまで計画と入力を保持する。以下の送信完了待ちは、記録処理の完了とは別の操作である。

```csharp
commands.Finish();
using IGraphicsSubmission submission = device.Queue.Submit([commands]);
await submission.WaitAsync();
// 実完了後にsubmission、commands、plan、入力の所有者を解放する。
```

待機のキャンセルやデバイス喪失の例外だけでは、GPUが資源を使い終えたとは判断しない。使用終了が未確認なら資源の所有者を残す。失敗時を単純なusingの逆順解放だけで処理しない。

### レイヤーと背景効果を合成する

レイヤーは親のクリップを合成時へ遅らせ、効果の後に全体の不透明度を適用する。背景効果は直前の有限な描画先を取得し、元の背景と効果の結果を被覆率で置換する。塗りとクリップを同じ標本位置で評価し、乗算済みアルファと描画順を保つ。

レイヤーの効果には`PipelineEffects`で実際の`ImageEffectPipeline`を渡す。効果も同じ資源スキーマと部品依存へ展開し、背景の取得、効果、合成の順序を維持する。以下は記録済みレイヤーから直接コンパイルする例で、記録と入力画像の作成は省略している。

```csharp
using var layered = DrawingPipelineTemplate2D.Compile(layeredList,
    targetInfo, device.Caps);
var frame = new DrawingFrameInput2D(targetInput,
    frameImages, resources, effectShaders: null);
parent.Invoke(layered.Template, frame);
```

`EffectShaders`はフレーム入力のnullableなフィールドであり、nullなら組込み版を使う。コンストラクターで値を渡すことと、nullを選ぶことを区別する。旧来の引数表へ登録する操作は不要であり、外部の`ImageEffectShaders`を渡す場合はその所有者もGPUの使用終了まで保持する。

任意の親グラフを変更する旧`Effects`コールバックと外部の描画方式は、互換経路に残す。テンプレート用のレイヤーに`Effects`を指定すると、宣言を変更する前に拒否する。`Effects`と`PipelineEffects`は同時に指定しない。

`Lumyte.Graphics.Drawing2D.RenderGraph`名前空間と直接Rendererの経路は保持する。ResourceManager参照も互換経路で扱い、未知の拡張を自動で再利用可能にする契約にはしない。

### 宣言量と依存を検査する

静的スキーマでも宣言数は無制限にしない。基準実装の宣言予算を引き継ぎ、資源65536個、部品4096個、アクセス宣言と依存辺それぞれ262144個、型付きのCPU入力フィールド4096個までとする。サンプラー、参照要件と子境界も対応する資源、アクセス、依存と部品の数へ含める。

宣言のコピー前と、子やアダプターを展開して親へ追加する前に残りの上限を確認する。全挿入を合計した展開後の量、配列長、個数とバイト数には検査付き算術を使い、ネイティブ確保より前に拒否する。子の深さも部品数の上限に含め、明示的なスタックで検査し、APIを経由するファクトリーの再帰と構築コールバックの再入を拒否する。任意のC#本体の停止性までは証明せず、作者はこの検査を通さない再帰や無制限の処理を記述しない。

構築時の自己参照、循環、他の定義の値と既定値を拒否する。最終コンパイルは初期化前の読取りと、生産者のない出力も拒否する。作者や挿入先の追加処理が途中で失敗した場合は、そのビルダーを封鎖し、部分的な定義をコンパイルも挿入もできない状態にする。

依存は型付きデータの辺と、同じ資源への書込み後の読取り、読取り後の書込み、書込み後の書込みから作る。子の返却値が早くできても、親の後続処理は子の全終端の完了を待つ。ここでの依存は既存の単一キューの順序と同期へ変換し、任意の並列記録を追加しない。

一つの生産者の値を複数の部品へ渡すと、その実行では同じ生産者と所有者を共有する。同じテンプレートを二回`Invoke`すると生産者も状態も二組になり、定義の再利用だけで共有実行にはならない。

### RenderGraphの宣言をアダプターへ限定する

`RenderGraph`の`AddPass`、資源宣言、読み書き宣言は専用アダプターの機能として残す。`Compile`は宣言を検査し、Graphicsの部品、資源スキーマ、依存と境界へ変換する。記録中に`AppendAsync`を再生してグラフを追加する方法は使わない。

`GraphicsPipelineTemplateBuilder`と`GraphicsPipelineBuilder`の両方から、命令的なパス追加、資源作成と取り込みを取り除く。後者は`Invoke`、最終`Compile`と実行資源の管理を担い、公開グラフエンジンを兼ねない。グラフハンドルを使う既存の呼び出しは、アダプター側の宣言へ移す必要がある。

アセンブリ間の変換には明示的な内部境界を設ける。`Lumyte.Graphics.Pipelines`が検査付きの内部`GraphicsAdapterLowering`を所有し、`Lumyte.Graphics.RenderGraph`だけを内部境界へアクセスできるアセンブリとして許可する。アダプターは完全な静的宣言を一括で渡し、返された通常の型付き`GraphicsPipelineTemplate<TFrame, TOutput>`を公開する。

内部境界も資源の出所、状態、範囲、依存の検査を省略できない。2Dや外部部品作者からこの内部境界は使わず、公開する型付き部品APIを使う。非公開メソッドへ別アセンブリから暗黙に到達できることを前提にしない。

アダプターの入力シンボルは`GraphicsTemplateTexture`などを保持する。`TextureField`、`BufferField`、`ShaderDataField`は、そのシンボルに対応する論理入力フィールドのメタデータだけを作る。実体の取得は通常の`GraphicsStageContract`へ宣言し、`Compile(contract)`が全入力との一対一対応を検査する。

以下は外部アセンブリから画像コピーを宣言する例である。単一ミップ、単一レイヤー、同じ大きさのコピー可能な画像とその初期状態の生成を省略する。実行時は型付きフレームだけを通常の`Invoke`へ渡す。

```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.RenderGraph;

var graph = new RenderGraph();
var source = graph.InputTexture(description, "source");
var destination = graph.InputTexture(description, "destination");
graph.AddPass("copy", context =>
{
    context.Commands.CopyTexture(
        new TextureCopyRegion { Texture = context.GetTexture(source),
            Width = description.Width, Height = description.Height },
        new TextureCopyRegion { Texture = context.GetTexture(destination),
            Width = description.Width, Height = description.Height });
}).UseTexture(source, TextureState.CopySource,
    new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead))
  .UseTexture(destination, TextureState.CopyDestination,
    new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite));
graph.MarkOutput(destination);

var descriptor = GraphicsResourceDescriptor.Texture(description);
var sourceNative = new GraphicsNativeResourceField<CopyFrame, IGraphicsTexture>(
    "source", descriptor, x => x.Source,
    x => new GraphicsResourceInitialState(x.SourceState, x.SourceScope));
var destinationNative = new GraphicsNativeResourceField<CopyFrame, IGraphicsTexture>(
    "destination", descriptor, x => x.Destination,
    x => new GraphicsResourceInitialState(x.DestinationState, x.DestinationScope));
var sourceField = graph.TextureField<CopyInput>(source, x => x.Source);
var destinationField = graph.TextureField<CopyInput>(destination, x => x.Destination);
var contract = new GraphicsStageContract<CopyFrame, CopyInput>(
    new GraphicsShape<CopyFrame>([sourceNative, destinationNative]),
    new GraphicsShape<CopyInput>([sourceField, destinationField]),
    [new GraphicsResourceOrigin(sourceField, GraphicsResourceSource.Field(sourceNative)),
     new GraphicsResourceOrigin(destinationField, GraphicsResourceSource.Field(destinationNative))],
    [], GraphicsStageEffects.None,
    inputProjection: x => new CopyInput(x.Resource(sourceNative), x.Resource(destinationNative)));
using var template = graph.Compile(contract);
using var parent = new GraphicsPipelineBuilder(device);
parent.Invoke(template, new CopyFrame(sourceTexture, sourceState, sourceScope,
    destinationTexture, destinationState, destinationScope));
using var plan = parent.Compile();
// 記録、送信、実完了待ちと所有者の保持は通常の利用例に従う。

sealed record CopyFrame(IGraphicsTexture Source, TextureState SourceState,
    BarrierScope SourceScope, IGraphicsTexture Destination,
    TextureState DestinationState, BarrierScope DestinationScope);
sealed record CopyInput(GraphicsResourceValue<IGraphicsTexture> Source,
    GraphicsResourceValue<IGraphicsTexture> Destination);
```

フィールドの宣言元、入力であること、型、記述子と出所をコンパイル時に検査する。別のグラフや出力専用のシンボルは拒否する。契約とシンボルの対応もコンパイルしたスナップショットに固定し、実行時に追加したり差し替えたりする別表は設けない。

### 公開APIの差分

以下は基準コミットとの差分であり、変更後は提案する宣言である。本文の例に必要なコンストラクターと型を示す。宣言の本文、既存の診断用メンバー、資源種類ごとの同形のオーバーロードは省略する。

Graphicsの作者に公開するのは型付きの接続と、閉じた部品定義である。

```diff
 namespace Lumyte.Graphics.Pipelines
 {
+    public readonly struct GraphicsValue<T>
+    {
+        public GraphicsShape<T> Shape { get; }
+        // フィールドの出所を投影するだけで、実行結果やGPU内容を読まない。
+        public GraphicsResourceValue<TResource> Resource<TResource>(GraphicsResourceField<T, TResource> field) where TResource : class;
+    }
+    public readonly struct GraphicsResourceValue<TResource> where TResource : class { }
+    public enum GraphicsStageEffects { None, Observable }
+    public enum GraphicsOutputSelection { All, None }
+    public enum GraphicsAccessKind { Read, Write, ReadWrite, Reference }
+    public sealed class GraphicsSubPipeline<T>
+    {
+        internal GraphicsSubPipeline();
+        public GraphicsValue<T> Input { get; }
+        // 子で作った値は返却値以外から親へ持ち出せない。
+        public GraphicsValue<R> Stage<A, R>(string name, GraphicsValue<A> input, GraphicsCpuStage<A, R> stage);
+        public GraphicsValue<R> Stage<A, R>(string name, GraphicsValue<A> input, GraphicsRecordingStage<A, R> stage);
+        public GraphicsValue<R> StageAsync<A, R>(string name, GraphicsValue<A> input, GraphicsAsyncCpuStage<A, R> stage);
+        public GraphicsValue<R> Stage<A, R>(string name, GraphicsValue<A> input, GraphicsCpuStageFactory<A, R> stage);
+        public GraphicsValue<R> Stage<A, R>(string name, GraphicsValue<A> input, GraphicsRecordingStageFactory<A, R> stage);
+        public GraphicsValue<R> StageAsync<A, R>(string name, GraphicsValue<A> input, GraphicsAsyncCpuStageFactory<A, R> stage);
+        public GraphicsValue<R> SubPipeline<A, R>(string name, GraphicsValue<A> input, Func<GraphicsSubPipeline<A>, GraphicsValue<R>> define);
+    }
     public sealed class GraphicsPipelineTemplateBuilder
     {
-        public GraphicsTemplateTexture CreateTexture(TextureDesc description, string name = "texture");
-        public GraphicsTemplateTexture InputTexture(TextureDesc description, string name = "input");
-        public GraphicsTemplateBuffer<T> CreateBuffer<T>(BufferDesc<T> description, string name = "buffer") where T : unmanaged;
-        public GraphicsTemplateBuffer<T> InputBuffer<T>(BufferDesc<T> description, string name = "buffer-input") where T : unmanaged;
-        public GraphicsTemplateShaderDataBuffer<T> ShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, string name = "shader-data", bool input = false, MemoryPreference memory = MemoryPreference.Automatic) where T : struct, IShaderArguments;
-        public GraphicsTemplatePass AddPass(string name, Action<GraphicsTemplateContext> record);
-        public GraphicsTemplatePass AddPass<T>(string name, Func<GraphicsTemplatePreparationContext, T> prepare, Action<GraphicsTemplateContext, T> record) where T : class, IDisposable;
-        public void MarkOutput(GraphicsTemplateTexture texture);
-        public void ExportTexture(GraphicsTemplateTexture texture, TextureState state, BarrierScope scope);
-        public void ExportBuffer(GraphicsTemplateStorage storage, BarrierScope scope);
-        public GraphicsPipelineTemplate Compile();
-        public GraphicsTemplateParameter<T> Parameter<T>();
+        // 契約は不変で、ネイティブ値の取得はInvokeごとに行う。入力根は一つだけ。
+        public GraphicsValue<TInput> Input<TFrame, TInput>(GraphicsStageContract<TFrame, TInput> contract);
+        public GraphicsValue<R> Stage<T, R>(string name, GraphicsValue<T> input, GraphicsCpuStage<T, R> stage);
+        public GraphicsValue<R> Stage<T, R>(string name, GraphicsValue<T> input, GraphicsRecordingStage<T, R> stage);
+        public GraphicsValue<R> StageAsync<T, R>(string name, GraphicsValue<T> input, GraphicsAsyncCpuStage<T, R> stage);
+        // 各Factoryは入力shapeを一度だけ特殊化してから接続する。
+        public GraphicsValue<R> Stage<T, R>(string name, GraphicsValue<T> input, GraphicsCpuStageFactory<T, R> stage);
+        public GraphicsValue<R> Stage<T, R>(string name, GraphicsValue<T> input, GraphicsRecordingStageFactory<T, R> stage);
+        public GraphicsValue<R> StageAsync<T, R>(string name, GraphicsValue<T> input, GraphicsAsyncCpuStageFactory<T, R> stage);
+        public GraphicsValue<R> SubPipeline<T, R>(string name, GraphicsValue<T> input, Func<GraphicsSubPipeline<T>, GraphicsValue<R>> define);
+        // Inputに使った同じ契約を必須とし、未接続の入力根を拒否する。
+        public GraphicsPipelineTemplate<TFrame, TOutput> Compile<TFrame, TInput, TOutput>(
+            GraphicsStageContract<TFrame, TInput> contract, GraphicsValue<TOutput> output);
     }
 }
```

資源スキーマと部品定義は以下の宣言を使う。フィールドの参照は入力と出力の所属を検査し、任意の文字列から資源を探索しない。

```diff
 namespace Lumyte.Graphics.Pipelines
 {
+    public abstract class GraphicsField
+    {
+        public string Name { get; }
+    }
+    public abstract class GraphicsResourceField : GraphicsField
+    {
+        public GraphicsResourceDescriptor Descriptor { get; }
+    }
+    public readonly record struct GraphicsResourceInitialState(TextureState State, BarrierScope Scope);
+    public sealed class GraphicsNativeResourceField<TFrame, TResource> : GraphicsResourceField where TResource : class
+    {
+        // 入力根だけに使う。readとinitialは純粋な取得関数として一度ずつ評価する。
+        public GraphicsNativeResourceField(string name, GraphicsResourceDescriptor<TResource> descriptor,
+            Func<TFrame, TResource> read, Func<TFrame, GraphicsResourceInitialState> initial);
+    }
+    public sealed class GraphicsInputField<TFrame, TValue> : GraphicsField
+    {
+        // freezeを指定しない値は借用する。不変性と寿命は呼び出し側の責務。
+        // GPU資源をこのフィールドへ隠さず、専用の資源フィールドで宣言する。
+        public GraphicsInputField(string name, Func<TFrame, TValue> read,
+            Func<TValue, TValue>? freeze = null);
+    }
+    public sealed class GraphicsInputProjection<TFrame>
+    {
+        internal GraphicsInputProjection();
+        // 取得済みの値のみを使い、取得関数を再評価しない。
+        public GraphicsResourceValue<TResource> Resource<TResource>(GraphicsNativeResourceField<TFrame, TResource> field) where TResource : class;
+        public TValue Value<TValue>(GraphicsInputField<TFrame, TValue> field);
+    }
+    public sealed class GraphicsResourceField<T, TResource> : GraphicsResourceField where TResource : class
+    {
+        public GraphicsResourceField(string name, GraphicsResourceDescriptor<TResource> descriptor,
+            Func<T, GraphicsResourceValue<TResource>> read);
+    }
+    public sealed class GraphicsShape<T>
+    {
+        // 空リストならGPU資源を含まないCPUデータのshapeとなる。
+        public GraphicsShape(IReadOnlyList<GraphicsField> fields);
+        public IReadOnlyList<GraphicsField> Fields { get; }
+    }
+    public abstract class GraphicsResourceDescriptor
+    {
+        public static GraphicsResourceDescriptor<IGraphicsTexture> Texture(TextureDesc description);
+        public static GraphicsResourceDescriptor<IGraphicsBuffer<T>> Buffer<T>(BufferDesc<T> description) where T : unmanaged;
+        public static GraphicsResourceDescriptor<IGraphicsShaderDataBuffer<T>> ShaderData<T>(ShaderArtifact artifact, ulong count, MemoryPreference memory = MemoryPreference.Automatic) where T : struct, IShaderArguments;
+    }
+    public sealed class GraphicsResourceDescriptor<TResource> : GraphicsResourceDescriptor where TResource : class
+    {
+        internal GraphicsResourceDescriptor();
+    }
+    // Fieldは入力フィールド、Logicalは定義内の論理資源を指す。
+    // Logicalは所有する定義と生産者を検査し、依存も伝播する。
+    public abstract record GraphicsResourceSource
+    {
+        public static GraphicsResourceSource Field(GraphicsResourceField input);
+        public static GraphicsResourceSource Logical<TResource>(GraphicsResourceValue<TResource> value) where TResource : class;
+        public static GraphicsResourceSource Allocation(GraphicsResourceDescriptor descriptor);
+    }
+    public sealed record GraphicsResourceOrigin(GraphicsResourceField Output,
+        GraphicsResourceSource Source);
+    public sealed record GraphicsResourceExport(GraphicsResourceField Field,
+        TextureState State, BarrierScope Scope);
+    public sealed record GraphicsResourceRange
+    {
+        public static GraphicsResourceRange Whole { get; }
+        public GraphicsResourceRange(ulong offset, ulong count);
+        public GraphicsResourceRange(TextureViewDesc view);
+    }
+    public sealed record GraphicsResourceAccess(GraphicsResourceField Field,
+        GraphicsAccessKind Kind, TextureState State, BarrierScope Scope,
+        GraphicsResourceRange Range, bool discard = false);
+    // 宣言は構築時にコピーし、画像ビューと要素範囲を検査する。
+    public abstract record GraphicsReferenceRequirement
+    {
+        public static GraphicsReferenceRequirement Texture<T>(GraphicsResourceField<T, IGraphicsTexture> field, TextureViewDesc view);
+        public static GraphicsReferenceRequirement Buffer<TPayload, T>(GraphicsResourceField<TPayload, IGraphicsBuffer<T>> field, ulong offset, ulong count) where T : unmanaged;
+        public static GraphicsReferenceRequirement ShaderData<TPayload, T>(GraphicsResourceField<TPayload, IGraphicsShaderDataBuffer<T>> field, ulong offset, ulong count) where T : struct, IShaderArguments;
+        public static GraphicsReferenceRequirement Sampler(SamplerDesc description);
+    }
+    public sealed class GraphicsStageContract<T, R>
+    {
+        // リストと記述子をコピーする。外部作用と出所が不完全なら拒否する。
+        public GraphicsStageContract(GraphicsShape<T> input, GraphicsShape<R> output,
+            IReadOnlyList<GraphicsResourceOrigin> origins,
+            IReadOnlyList<GraphicsResourceAccess> accesses, GraphicsStageEffects effects,
+            IReadOnlyList<GraphicsResourceExport>? exports = null,
+            IReadOnlyList<GraphicsReferenceRequirement>? references = null,
+            Func<GraphicsInputProjection<T>, R>? inputProjection = null,
+            Action<T>? validateInput = null);
+        // inputProjectionを持つ契約だけをInput/アダプターのCompileへ渡せる。
+        // validateInputは根の取得前に一度だけ実行し、個数等を検査する。
+        // 通常のStage契約は論理データを接続し、この二つのコールバックを持たない。
+    }
+    public sealed class GraphicsCpuStage<T, R>
+    {
+        public GraphicsCpuStage(GraphicsStageContract<T, R> contract,
+            Func<GraphicsCpuStageContext, T, R> body);
+    }
+    public sealed class GraphicsAsyncCpuStage<T, R>
+    {
+        public GraphicsAsyncCpuStage(GraphicsStageContract<T, R> contract,
+            Func<GraphicsCpuStageContext, T, CancellationToken, ValueTask<R>> body);
+    }
+    public sealed class GraphicsRecordingStage<T, R>
+    {
+        public GraphicsRecordingStage(GraphicsStageContract<T, R> contract,
+            Func<GraphicsRecordingStageContext, T, R> body);
+    }
+    // CPUと非同期CPUのFactoryも同形とし、戻り値の部品型だけを変える。
+    // 特殊化中のネイティブ確保を禁止し、結果の静的契約を構築時に検査する。
+    public sealed class GraphicsRecordingStageFactory<T, R>
+    {
+        public GraphicsRecordingStageFactory(Func<GraphicsShape<T>, GraphicsRecordingStage<T, R>> specialize);
+    }
+    public sealed class GraphicsCpuStageFactory<T, R>
+    {
+        public GraphicsCpuStageFactory(Func<GraphicsShape<T>, GraphicsCpuStage<T, R>> specialize);
+    }
+    public sealed class GraphicsAsyncCpuStageFactory<T, R>
+    {
+        public GraphicsAsyncCpuStageFactory(Func<GraphicsShape<T>, GraphicsAsyncCpuStage<T, R>> specialize);
+    }
+    public sealed class GraphicsCpuStageContext
+    {
+        internal GraphicsCpuStageContext();
+        // 部分所有者を即時登録する。宣言外のGPU資源を生成する許可ではない。
+        public void Own(IDisposable owner);
+        public GraphicsResourceValue<TResource> Output<T, TResource>(GraphicsResourceField<T, TResource> field) where TResource : class;
+        public GraphicsResourceDescriptor<TResource> Describe<TResource>(GraphicsResourceValue<TResource> resource) where TResource : class;
+        // 宣言済みの正確な登録だけを返す。GPU内容やネイティブ資源は返さない。
+        public IGpuRef<IGraphicsTextureView> TextureReference(GraphicsResourceValue<IGraphicsTexture> texture, TextureViewDesc view);
+        public IGpuRef<T> BufferReference<T>(GraphicsResourceValue<IGraphicsBuffer<T>> buffer, ulong offset, ulong count) where T : unmanaged;
+        public IGpuRef<T> ShaderDataReference<T>(GraphicsResourceValue<IGraphicsShaderDataBuffer<T>> buffer, ulong offset, ulong count) where T : struct, IShaderArguments;
+        public IGpuRef<IGraphicsSampler> SamplerReference(SamplerDesc description);
+        // UploadかつHostWriteの宣言範囲だけをマップして書き、必ずアンマップする。
+        // メモリは処理終了まで借用する。送信、GPUコピー、ホスト読戻しは行わない。
+        public ValueTask WriteUploadAsync<T>(GraphicsResourceValue<IGraphicsBuffer<T>> buffer,
+            ulong elementOffset, ReadOnlyMemory<T> values, CancellationToken cancellationToken = default) where T : unmanaged;
+        public ValueTask WriteShaderDataUploadAsync<T>(GraphicsResourceValue<IGraphicsShaderDataBuffer<T>> buffer,
+            ulong elementOffset, ReadOnlyMemory<T> values, CancellationToken cancellationToken = default) where T : struct, IShaderArguments;
+    }
+    public sealed class GraphicsRecordingStageContext
+    {
+        internal GraphicsRecordingStageContext();
+        public IGraphicsCommandBuffer Commands { get; }
+        public TResource Resolve<TResource>(GraphicsResourceValue<TResource> resource) where TResource : class;
+        public GraphicsResourceValue<TResource> Output<T, TResource>(GraphicsResourceField<T, TResource> field) where TResource : class;
+    }
 }
```

凍結した契約を持つテンプレートだけを、型付き入力で挿入する。`Invoke`は入力契約を変更せず、検査済みの値から独立した実行環境を作る。

```diff
 namespace Lumyte.Graphics.Pipelines
 {
-    public sealed class GraphicsPipelineTemplate : IDisposable
+    public sealed class GraphicsPipelineTemplate<TFrame, TOutput> : IDisposable
     {
+        // InputとCompileが検査した契約とメタデータだけから生成する。
+        internal GraphicsPipelineTemplate();
         public int PassCount { get; }
         public int TextureCount { get; }
+        // 新しいInvokeだけを閉じ、既に挿入した実行の寿命は変えない。
         public void Dispose();
     }
     public class GraphicsPipelineBuilder : IDisposable
     {
-        public GraphicsPipelinePass AddPass(string name, Action<GraphicsPipelineContext> record);
-        public GraphicsPipelineTexture CreateTexture(TextureDesc desc, string? name = null);
-        public GraphicsPipelineTexture ImportTexture(IGraphicsTexture texture, TextureState initialState, BarrierScope initialScope, string? name = null);
-        public GraphicsPipelineBuffer<T> CreateBuffer<T>(BufferDesc<T> desc, string? name = null) where T : unmanaged;
-        public GraphicsPipelineBuffer<T> ImportBuffer<T>(IGraphicsBuffer<T> buffer, BarrierScope initialScope, string? name = null) where T : unmanaged;
-        public GraphicsPipelineShaderDataBuffer<T> ImportShaderDataBuffer<T>(IGraphicsShaderDataBuffer<T> buffer, BarrierScope initialScope, string? name = null) where T : struct, IShaderArguments;
-        public GraphicsPipelineBuffer<T> GetOrImportBuffer<T>(IGraphicsBuffer<T> buffer, BarrierScope initialScope, string? name = null) where T : unmanaged;
-        public GraphicsPipelineShaderDataBuffer<T> GetOrImportShaderDataBuffer<T>(IGraphicsShaderDataBuffer<T> buffer, BarrierScope initialScope, string? name = null) where T : struct, IShaderArguments;
-        public GraphicsPipelineShaderDataBuffer<T> CreateShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, string? name = null) where T : struct, IShaderArguments;
-        public GraphicsPipelineBuffer<T> CreateShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, string? name = null, BufferUsage usage = BufferUsage.ShaderRead | BufferUsage.CopyDestination) where T : unmanaged;
-        public GraphicsPipelineBuilder MarkOutput(GraphicsPipelineResource resource);
-        public GraphicsPipelineBuilder ExportTexture(GraphicsPipelineTexture texture, TextureState state, BarrierScope scope);
-        public GraphicsPipelineBuilder ExportBuffer<T>(GraphicsPipelineBuffer<T> buffer, BarrierScope scope) where T : unmanaged;
-        public GraphicsPipelineBuilder ExportShaderDataBuffer<T>(GraphicsPipelineShaderDataBuffer<T> buffer, BarrierScope scope) where T : struct, IShaderArguments;
-        public GraphicsPipelineTemplateInstance Invoke(GraphicsPipelineTemplate template, IReadOnlyDictionary<GraphicsTemplateTexture, GraphicsPipelineTexture>? inputs = null, GraphicsTemplateArguments? arguments = null);
+        public GraphicsPipelineTemplateInstance Invoke<TFrame, TOutput>(
+            GraphicsPipelineTemplate<TFrame, TOutput> template, TFrame input,
+            GraphicsOutputSelection outputs = GraphicsOutputSelection.All);
         public CompiledGraphicsPipeline Compile(long frameId = 0, GraphicsPipelineCaptureOptions? capture = null);
     }
     public sealed partial class CompiledGraphicsPipeline
     {
+        // 記録までを担当し、Finish、Submit、GPU完了待ちは行わない。
+        public ValueTask RecordAsync(IGraphicsCommandBuffer commands,
+            CancellationToken cancellationToken = default);
     }
 }
```

`GraphicsResourceExport`は部品出力の最終状態を宣言し、外部への公開をルートとして扱う。Presentは借用したスワップチェーン画像だけに許可し、既存の状態と同期範囲の検査を維持する。

`GraphicsTemplatePass`と`GraphicsPipelinePass`の公開する`UseTexture`、`UseBuffer`、`UseShaderDataBuffer`、`DependsOn`なども、パイプラインの公開型から除く。`UseSampler`、ローカル資源宣言、`KeepAlive`もアダプター専用とする。単にメソッド名を`Stage`へ変えた可変パスオブジェクトは残さない。

この差分は基準時点に存在しない準備専用ビルダーを追加しない。公開する準備専用のパイプライン、値、ビルダーは設けず、一般の型付き接続だけを使う。

RenderGraphの可変パスと記録コンテキストは、アダプターの名前空間へ限定する。旧入力シンボルの型は互換の識別子として残すが、パイプラインの作者メソッドからは返さない。以下は上のコピー例と、バッファ入力の対応に必要な宣言である。

```diff
 namespace Lumyte.Graphics.RenderGraph
 {
     public sealed class RenderGraph
     {
         public GraphicsTemplateTexture InputTexture(TextureDesc description, string name = "input");
         public GraphicsTemplateBuffer<T> InputBuffer<T>(BufferDesc<T> description, string name = "buffer-input") where T : unmanaged;
-        public GraphicsTemplatePass AddPass(string name, Action<GraphicsTemplateContext> record);
+        public RenderGraphPass AddPass(string name, Action<RenderGraphRecordingContext> record);
         public void MarkOutput(GraphicsTemplateTexture texture);
-        public GraphicsPipelineTemplate Compile();
+        public GraphicsPipelineTemplate<TFrame, RenderGraphOutput> Compile<TFrame, TInput>(GraphicsStageContract<TFrame, TInput> contract);
+        // シンボルと論理フィールドを構築時に関連付ける。実体は契約だけが取得する。
+        public GraphicsResourceField<TInput, IGraphicsTexture> TextureField<TInput>(GraphicsTemplateTexture input,
+            Func<TInput, GraphicsResourceValue<IGraphicsTexture>> read);
+        public GraphicsResourceField<TInput, IGraphicsBuffer<T>> BufferField<TInput, T>(GraphicsTemplateBuffer<T> input,
+            Func<TInput, GraphicsResourceValue<IGraphicsBuffer<T>>> read) where T : unmanaged;
+        public GraphicsResourceField<TInput, IGraphicsShaderDataBuffer<T>> ShaderDataField<TInput, T>(GraphicsTemplateShaderDataBuffer<T> input,
+            Func<TInput, GraphicsResourceValue<IGraphicsShaderDataBuffer<T>>> read) where T : struct, IShaderArguments;
         public GraphicsTemplateShaderDataBuffer<T> ShaderDataBuffer<T>(ShaderArtifact artifact,
             ulong count, string name = "shader-data", bool input = false,
             MemoryPreference memory = MemoryPreference.Automatic) where T : struct, IShaderArguments;
     }
+    public sealed class RenderGraphPass
+    {
+        public RenderGraphPass UseTexture(GraphicsTemplateTexture texture, TextureState state, BarrierScope scope, bool discard = false);
+        public RenderGraphPass UseBuffer<T>(GraphicsTemplateBuffer<T> buffer, BarrierScope scope, ulong offset = 0, ulong? count = null, bool discard = false) where T : unmanaged;
+        public RenderGraphPass UseShaderDataBuffer<T>(GraphicsTemplateShaderDataBuffer<T> buffer, BarrierScope scope, ulong offset = 0, ulong? count = null, bool discard = false) where T : struct, IShaderArguments;
+        public RenderGraphPass DependsOn(RenderGraphPass pass);
+        public RenderGraphPass KeepAlive();
+        // ビュー、サンプラー、資源の作成とエクスポートもアダプターだけに残す。
+    }
+    public sealed class RenderGraphRecordingContext
+    {
+        public IGraphicsCommandBuffer Commands { get; }
+        public IGraphicsTexture GetTexture(GraphicsTemplateTexture texture);
+        public IGraphicsBuffer<T> GetBuffer<T>(GraphicsTemplateBuffer<T> buffer) where T : unmanaged;
+        public IGraphicsShaderDataBuffer<T> GetShaderDataBuffer<T>(GraphicsTemplateShaderDataBuffer<T> buffer) where T : struct, IShaderArguments;
+    }
+    public sealed class RenderGraphOutput { internal RenderGraphOutput(); }
 }
```

2D側も同じ契約と型付き入力を使う。記録と契約を分けて管理したくない利用者は直接`Compile`を使い、部品作者は`Contract`と`Declare`を使う。

```diff
 namespace Lumyte.Graphics.Drawing2D.RenderGraph
 {
+    // これは今回借用するデータであり、可変の資源表ではない。
+    public readonly record struct DrawingTextureInput2D(IGraphicsTexture Texture,
+        TextureState InitialState, BarrierScope InitialScope);
+    public sealed record DrawingFrameInput2D
+    {
+        public DrawingFrameInput2D(DrawingTextureInput2D target,
+            IReadOnlyList<DrawingTextureInput2D> textures,
+            DrawingPipelineResources2D resources, ImageEffectShaders? effectShaders);
+        public DrawingTextureInput2D Target { get; }
+        public IReadOnlyList<DrawingTextureInput2D> Textures { get; }
+        public DrawingPipelineResources2D Resources { get; }
+        public ImageEffectShaders? EffectShaders { get; }
+    }
+    public sealed class DrawingPipelineTemplate2D : IDisposable
+    {
+        public static DrawingPipelineTemplate2D Compile(DrawList2D list,
+            DrawingTargetInfo2D target, DeviceCaps capabilities,
+            CancellationToken cancellationToken = default,
+            Action<int, IGraphicsTextureView>? inputDiscovered = null);
+        public static DrawingPipelineTemplate2D Compile(RenderGraphDrawList2D list,
+            DrawingTargetInfo2D target, DeviceCaps capabilities,
+            CancellationToken cancellationToken = default,
+            Action<int, IGraphicsTextureView>? inputDiscovered = null);
+        // 元のリストはContractへ直接渡す。ここではその入力から部品を接続する。
+        public static GraphicsValue<DrawOutput> Declare(GraphicsPipelineTemplateBuilder builder,
+            GraphicsValue<DrawInput> input);
+        public GraphicsStageContract<DrawingFrameInput2D, DrawInput> Contract { get; }
+        public GraphicsPipelineTemplate<DrawingFrameInput2D, DrawOutput> Template { get; }
+        public void Dispose();
+    }
+    // 今回の論理入力と部品データ。ネイティブ所有者を公開するgetterは持たない。
+    public sealed class DrawInput { internal DrawInput(); }
+    public sealed class GeometryDraw { internal GeometryDraw(); }
+    public sealed class ReferencedDraw { internal ReferencedDraw(); }
+    public sealed class PreparedDraw { internal PreparedDraw(); }
+    public sealed class DrawOutput { internal DrawOutput(); }
+    public static class DrawingStages
+    {
+        // 配列をコピーし、画像の順序はコンパイル中だけ通知する。
+        // 戻り値は通常の不変な契約であり、解析用の独立した型は追加しない。
+        public static GraphicsStageContract<DrawingFrameInput2D, DrawInput> Contract(
+            DrawList2D list, DrawingTargetInfo2D target, DeviceCaps capabilities,
+            CancellationToken cancellationToken = default,
+            Action<int, IGraphicsTextureView>? inputDiscovered = null);
+        public static GraphicsStageContract<DrawingFrameInput2D, DrawInput> Contract(
+            RenderGraphDrawList2D list, DrawingTargetInfo2D target, DeviceCaps capabilities,
+            CancellationToken cancellationToken = default,
+            Action<int, IGraphicsTextureView>? inputDiscovered = null);
+        public static GraphicsResourceValue<IGraphicsTexture> Target(GraphicsValue<DrawInput> input);
+        public static GraphicsCpuStageFactory<DrawInput, GeometryDraw> BuildGeometry { get; }
+        public static GraphicsCpuStageFactory<GeometryDraw, ReferencedDraw> ResolveReferences { get; }
+        public static GraphicsAsyncCpuStageFactory<ReferencedDraw, PreparedDraw> PrepareUploadAsync { get; }
+        public static GraphicsRecordingStageFactory<PreparedDraw, DrawOutput> Draw2D(GraphicsResourceValue<IGraphicsTexture> target);
+    }
+    public sealed class DrawingPipelineResources2D : IDisposable
+    {
+        public DrawingPipelineResources2D(IGraphicDevice device);
+        public void Dispose();
+    }
     public sealed record LayerOptions2D
     {
+        public ImageEffectPipeline? PipelineEffects { get; init; }
     }
     public sealed record BackdropEffectOptions2D
     {
+        public ImageEffectPipeline? PipelineEffects { get; init; }
     }
 }
```

内部アダプター境界は公開APIに含めない。以下は別アセンブリからの到達範囲を明示するための内部契約である。

```diff
+// Lumyte.Graphics.Pipelinesのアセンブリ属性。
+[assembly: InternalsVisibleTo("Lumyte.Graphics.RenderGraph")]
+namespace Lumyte.Graphics.Pipelines
+{
+    internal static class GraphicsAdapterLowering
+    {
+        // パイプライン側で定義する不変の静的宣言データ。
+        // 閉じた資源スキーマと依存を全検査して通常のテンプレートへ変換する。
+        internal static GraphicsPipelineTemplate<TFrame, TOutput> Compile<TFrame, TInput, TOutput>(
+            GraphicsAdapterDeclaration<TInput, TOutput> declaration, GraphicsStageContract<TFrame, TInput> contract);
+    }
+    internal sealed class GraphicsAdapterDeclaration<TInput, TOutput>
+    {
+        // アダプターのパス名、固定アクセス、出所、出力、依存、記録本体を
+        // コピーした不変スナップショットを保持する内部DTO。
+    }
+}
```

## 検討した代替案

比較した案と不採用理由は以下のとおりである。

- **パス追加をStageへ改名する案**: 移行量は少ないが、命令的なグラフ宣言と部品の型付き接続を区別できない。
- **準備専用の公開ビルダーを分ける案**: CPU準備をまとめられるが、部品作者が二種類の接続と境界を管理することになる。
- **レンダラー全体を一つの非同期処理で包む案**: 接続は少なく済むが、資源の出所、部品の差し替え、準備と描画の境界が隠れる。
- **準備済み資源を定義へ保存する案**: 既存の準備を使えるが、別の実行の資源を持ち越してしまう。
- **準備を実行の外で終える案**: 既存APIに近いが、同じ実行でキャンセルと開始済み処理の完了待ちを管理できない。

型付きの接続へ静的なGraphicsメタデータを結び付ける方法を採用する。能力の異なるコンテキストを使い、準備と描画の終了管理は共通の実行基盤へ任せる。

## 結果と影響

利用者は2D描画と画像効果を同じGraphicsテンプレートへ接続できる。部品作者はスキーマと型付き処理を構成し、全挿入を展開した後に不要な準備と描画を除去する。

追加責務と互換性への影響は以下のとおりである。

- 描画内容や資源の構造を変える場合は再コンパイルする。
- 実行ごとの画像、描画先、シェーダーと所有者を、凍結した契約に従う型付き入力で渡す。
- 外部部品作者は資源の出所とアクセスを宣言し、隠れた捕捉を避ける。
- GPUの使用終了を確認してから資源を解放する。
- パイプライン上の命令的な資源宣言は破壊的に変更し、RenderGraphアダプターの宣言へ移す。
- 任意の旧コールバックと、静的スキーマを提供しないカスタム方式は互換経路で使う。

対象は静的スキーマと単一キューの記録である。一般のCPU関数からGPU依存を推測せず、実行時に増える資源構造や自動送信、暗黙のホスト読戻しは扱わない。

受け入れ条件として、取得関数の一度だけの評価、明示したコピーと借用の区別、複数実行の資源分離、出所の誤接続の拒否、子境界での対応の維持を確認する。不要な準備の抑止と、観測可能なCPU作用や外部書込みの保持も検証する。固定参照とパッキングの順序、キャンセル、元例外、部分構築、解放の再試行を確認する。

レイヤーと背景効果は、直接描画との比較と独立した期待画素で検証する。外部アセンブリの部品作者が契約を構築できることを確認し、NativeAOTでは実送信と画素の読戻しを行う。ソフトウェアGPUでの確認を、実ハードウェアや全バックエンドでの保証に置き換えない。
