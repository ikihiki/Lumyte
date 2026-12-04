# ADR-GRAPHICS-0074: 資源契約を持つ型付きGraphics部品を接続する

- 状態: 採用
- 日付: 2026-12-04
- 基準コミット: `e333ff63d17ab7390041908ff0f840f3fec4cf62`
- 変更関係: 一部変更
- 変更元: [GRAPHICS-0072の決定](GRAPHICS-0072-image-effect-pipelines.md#決定)
- 変更対象: 共通Graphicsテンプレートの作者API、入力契約、実行ごとの準備と資源保持、RenderGraphの単独利用境界
- 継続する判断: 共通テンプレートへの資源管理の集約、画像効果の合成規則

## 背景

Graphics部品の作者はCPUの準備とGPUの記録を接続し、資源の出所と寿命を管理する。基準時点のテンプレートは命令的な資源宣言とパス追加を公開し、型付きの処理結果だけではGPUの読み書きを表せない。再利用する定義に準備済み資源を保存すると、別の実行へ資源を持ち越してしまう。

比較元は基準コミットの以下のソースである。

- `src/Graphics/Lumyte.Graphics.Pipelines/GraphicsPipelineTemplateBuilder.cs`の`AddPass`と`Compile`は資源と依存を命令的に宣言する。
- `src/Graphics/Lumyte.Graphics.Pipelines/GraphicsPipelineBuilder.cs`の`ImportTexture`と`Invoke`は入力資源を別の対応表で渡す。
- `src/Graphics/Lumyte.Graphics.RenderGraph/RenderGraph.cs`の`Compile`は共通テンプレートを返す。

## 決定

Graphicsの作者APIを`Stage`、`StageAsync`、`SubPipeline`へ統一し、資源契約を型付きの接続へ結び付ける。入力部品を含む各部品が、それぞれ不変の資源契約を持ち、準備と同期記録を同じ実行で管理する。命令的な宣言はRenderGraphへ限定し、単独利用では共通パイプラインの概念を呼び出し側へ要求しない。

### 利用者の変更前・変更後

同じ画像コピーを比較する。以下は基準時点のAPIであり、画像、デバイス、記述子と初期状態の生成は省略する。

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
using var template = graph.Compile();
using var parent = new GraphicsPipelineBuilder(device);
var sourceResource = parent.ImportTexture(sourceTexture, sourceState, sourceScope);
var destinationResource = parent.ImportTexture(destinationTexture, destinationState, destinationScope);
parent.Invoke(template, new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture>
{
    [source] = sourceResource, [destination] = destinationResource,
});
using var plan = parent.Compile();
using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
plan.Record(commands);
commands.Finish();
using IGraphicsSubmission submission = device.Queue.Submit([commands]);
await submission.WaitAsync();
// GPU実完了後にsubmission、commands、plan、parent、templateを解放する。
// 外側の所有者は両画像を実完了まで保持する。
```

変更後は以下の単独利用APIを使う。単一ミップ、単一レイヤーで同寸のコピー可能な画像と、その初期状態の生成だけを省略する。グラフの作成から送信と正常終了時の解放まで、RenderGraphとAbstractionsの型だけで記述できる。

```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.RenderGraph;

using var graph = new RenderGraph(device);
var source = graph.ImportTexture(sourceTexture, sourceState, sourceScope, "source");
var destination = graph.ImportTexture(destinationTexture, destinationState,
    destinationScope, "destination");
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
using CompiledRenderGraph plan = graph.Compile();
using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
await plan.RecordAsync(commands, cancellationToken);
commands.Finish();
using IGraphicsSubmission submission = device.Queue.Submit([commands]);
await submission.WaitAsync();
// GPU実完了後にsubmission、commands、plan、graphを解放する。
// 外側の所有者は両画像を実完了まで保持する。
```

`RecordAsync`は準備と記録を行い、送信は行わない。失敗時は以下の解放契約に従い、単純な逆順解放だけで使用終了を判断しない。

### 定義と実行ごとの入力を分ける

入力部品の契約には型付きフィールドの取得関数と静的スキーマを保持する。スキーマは資源の種類、寸法、ビュー、範囲とシェーダー引数のABIを表し、宣言リストは予算検査後にコピーして凍結する。ネイティブ所有者や準備状態は定義へ保存せず、型付きフレーム入力から実行ごとに借用する。

`Invoke(template, frame)`は取得した実体、初期状態と同期範囲を実行側へ保存する。記述子、ABI、状態、範囲と実体の同一性による別名を、最終カリングと準備より前に検査する。契約以外の資源表や引数表を渡す経路は設けない。

一般の型付き入力を自動で深くコピーする保証はない。スカラーやサービスには必要に応じて明示的なコピー関数を指定する。未コピーの配列やネイティブ所有者は借用であり、呼び出し側は取得中に変更せずGPU使用終了まで保持する。

同じテンプレートを別の入力で再利用しても、取得した値と準備状態は混ざらない。資源スキーマを変える場合は再コンパイルする。一般の資源の同一デバイス所属、外部操作との直列化と寿命は呼び出し側が保証する。

### 部品を同じ作者APIで接続する

`Contract`はテンプレート全体の属性ではなく、入力部品を含む各部品の属性とする。`GraphicsInputStage<TFrame, TInput>`はネイティブ入力の取得とCPUデータの投影を宣言する。通常のCPU部品と記録部品も、自身の入力、出力、資源の出所とアクセスを契約に持つ。

`Input(inputStage)`で入力部品を登録し、`Compile(output)`で部品群、各部品の契約、接続と返却値を集約する。コンパイル時に全体用の契約を渡さず、テンプレートにも単一の`Contract`を設けない。入力根は一つとし、未接続、別の定義の返却値とフレーム型の不一致は拒否する。

以下の非ジェネリックなビルダーでは、`Compile`の型引数を明示する。`GraphicsValue<TOutput>`だけからフレーム型は推論できないためであり、実行時にも登録した入力部品のフレーム型と照合する。

`GraphicsValue<T>`は処理結果への依存を表し、ホスト側から結果を取り出す機能を持たない。別の定義の値や既定値は構築時に拒否する。入力スキーマを受け取るファクトリーは構築時に一度だけ特殊化し、部品のメタデータを固定する。

以下は後述する画像部品`component`を子境界へ接続する例である。`inputStage`と`component`は次節の公開コンストラクターで作る。

```csharp
var input = pipeline.Input(inputStage);
var adjusted = pipeline.SubPipeline("image", input, child =>
    child.Stage("adjust", child.Input, component));
using var template = pipeline.Compile<ImageFrame, ImagePayload>(adjusted);
```

子入力にも同じ資源の出所を写し、子の返却値と全終端の完了依存を親へ返す。子の途中の値は返却値以外から親へ持ち出せない。準備済み所有者は今回の実行へ属し、再利用する定義に捕捉しない。

### 外部部品作者が資源の構造を宣言する

一般の`Func<T, TResult>`からGPU資源の出所や読み書きは推測しない。外部作者は入力と出力の`GraphicsShape<T>`、資源の出所、アクセス、観測可能な副作用を持つ`GraphicsStageContract<T, TResult>`を必ず渡す。裸の関数だけを受け取るGraphics用`Stage`は設けない。

スキーマはフィールドの型と所属を検査する。入力根のネイティブ資源には専用フィールドを使い、通常の部品の資源フィールドは静的記述子と論理資源のアクセサーで構成する。出力の各フィールドは入力からの引き継ぎか、静的記述子による新規確保のどちらかを宣言する。新規確保は出力メタデータであり、ビルダー上で資源を作る操作ではない。

以下は外部作者が画像の取得方法と、論理画像を引き継ぐCPU部品を定義する例である。画像の記述子と実体、挿入先の生成は省略する。入力の取得は契約の投影だけが行い、部品本体には論理画像を渡す。

```csharp
var pipeline = new GraphicsPipelineTemplateBuilder();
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
var inputStage = new GraphicsInputStage<ImageFrame, ImageInput>(inputContract);
var componentContract = new GraphicsStageContract<ImageInput, ImagePayload>(
    inputShape, new GraphicsShape<ImagePayload>([result]),
    [new GraphicsResourceOrigin(result, GraphicsResourceSource.Field(logical))], [],
    GraphicsStageEffects.None);
var component = new GraphicsCpuStage<ImageInput, ImagePayload>(componentContract,
    (_, x) => new ImagePayload(x.Image, x.Multiplier * 2));
var value = pipeline.Input(inputStage);
var adjusted = pipeline.Stage("adjust", value, component);
using var template = pipeline.Compile<ImageFrame, ImagePayload>(adjusted);
parent.Invoke(template, new ImageFrame(frameTexture, initialState, initialScope, 0.5f));

sealed record ImageFrame(IGraphicsTexture Image, TextureState State,
    BarrierScope Scope, float Multiplier);
sealed record ImageInput(GraphicsResourceValue<IGraphicsTexture> Image, float Multiplier);
sealed record ImagePayload(GraphicsResourceValue<IGraphicsTexture> Image, float Multiplier);
```

`GraphicsNativeResourceField`は静的記述子と実行時の取得関数を持つ。初期状態の取得関数も一度だけ評価し、バッファでは`TextureState.Undefined`と初期同期範囲を使う。`GraphicsInputField`は通常のCPUデータや借用サービスの取得方法を定義する。

契約の`inputProjection`は取得済みの値から論理入力を作る。`GraphicsInputProjection.Resource`は検査済みの論理資源だけを返し、元の入力オブジェクトやネイティブ資源を公開しない。外部部品の作者も同じ公開コンストラクターで画像、バッファ、シェーダーデータの入力を宣言できる。

`Input`に渡す入力部品の契約の資源出力は、宣言したネイティブ入力フィールドからの投影に限る。資源の新規確保や観測可能な作用は通常の部品へ宣言する。

入力部品の契約にある投影は値の取得と論理化だけを行い、シェーダー生成、マップ、転送データのパッキングや所有資源の確保を行わない。これらの準備は引き続きコンパイル済み実行のCPU部品で行う。取得関数、コピー関数と事前検査は純粋な処理とし、作者は外側の可変なビューや所有者を捕捉しない。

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

型付きサービスは入力契約のCPUフィールドで借用する。サービス内部の資源まで静的に証明する保証はなく、作者はサービスや取得関数で宣言を迂回しない。不変のCPUデータだけを定義へ保存し、実際の所有者は今回の入力から受け取る。

実行ごとに`RecordingEnvironment`と子の状態を作る。既存の中立計画の開始、終了、依存と完了待ちを使い、別のスケジューラーは追加しない。子境界自体はExecutionへのCommand投入を意味しない。

子がスキップされた場合は本体と資源確保を行わない。失敗やキャンセルでは開始済みの子だけを完了まで待つ。後続の記録は準備の成功と子境界の完了を両方必要とする。

登録と固定参照の確定はパッキングの前に行う。資源とABIは静的メタデータで宣言し、実行中に宣言を増やさない。ネイティブのシェーダー、固定参照と部品状態は今回の環境で生成する。

CPUの値依存とGPU資源の依存は区別する。`GraphicsValue<T>.Resource(field)`はスキーマのフィールドから論理資源だけを投影する。例えば出力に確保した一時画像を、次の記録部品の入力へ渡せる。

GPU部品の出力は資源の未来の内容を表し、後続CPU部品は論理参照を受け渡せるが、その内容を読み出せない。CPUコンテキストはネイティブ資源を返さず、GPU上の書込みをホスト上のデータ生成と取り違えない。ホスト読戻しは送信と実完了待ちを必要とする別操作であり、この単一キューの記録APIが自動で実行するものではない。

同期の`Record`は同期定義に残し、非同期定義では消費前に拒否する。同じ計画を`RecordAsync`で開始できる。

```csharp
try { plan.Record(commands); }
catch (InvalidOperationException) { /* 非同期定義は未消費のまま。 */ }
await plan.RecordAsync(commands, cancellationToken);
```

### 宣言済みの画像ビューと描画スコープを使う

同期記録部品は`CreateTextureView`、`BeginRenderPass`、`BeginComputePass`を使える。これらは既に宣言した資源へ命令を記録する操作であり、パス追加や資源スキーマの変更ではない。既存の`GraphicsPipelineRenderEncoder`と`GraphicsPipelineComputeEncoder`は共通の同期記録用としてPipelinesに残し、ImageEffectsとPipelinesからRenderGraphへの依存を追加しない。

画像ビューは部品の`accesses`へ`GraphicsResourceRange(view)`で正確な記述子を宣言する。`CreateTextureView`と添付画像の`ViewDesc`は、その部品に属する論理画像と宣言済みのビュー範囲へ一致させる。既定のビューを使う場合も、記述子に基づいて正規化した同じ範囲を宣言する。

取得するビューは計画から借用し、呼び出し側は直接破棄しない。同じ挿入の同じ論理画像と正規化した記述子には同じビューを使い、別の挿入とは寿命を分ける。ビューもGPUの実使用終了まで保持し、記録失敗時には先のキャンセルと解放の契約に従う。

ビューの宣言量には有限の上限を設け、展開後の宣言と重複除去後の必要数をネイティブビューの確保前に検査する。実行中の異なる記述子の要求で宣言を増やさない。上限と計数方法は宣言量の節に従う。

以下は外部作者が宣言済み画像を消去する記録部品を接続する例である。前の画像入力例の`inputStage`、`inputShape`、`logical`、`result`と`descriptor`を使い、別のビルダーへ接続する。画像は単一ミップ、単一レイヤーとし、記述子のusageは添付画像への書込みを許可する。

```csharp
var view = new TextureViewDesc { MipLevelCount = 1, ArrayLayerCount = 1 };
var scope = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
var clearContract = new GraphicsStageContract<ImageInput, ImagePayload>(
    inputShape, new GraphicsShape<ImagePayload>([result]),
    [new GraphicsResourceOrigin(result, GraphicsResourceSource.Field(logical))],
    [new GraphicsResourceAccess(result, GraphicsAccessKind.Write,
        TextureState.ColorAttachment, scope, new GraphicsResourceRange(view), discard: true)],
    GraphicsStageEffects.None);
var clear = new GraphicsRecordingStage<ImageInput, ImagePayload>(clearContract,
    (context, value) =>
    {
        var target = context.Output(result);
        var borrowedView = context.CreateTextureView(target, view);
        // borrowedViewは借用であり、Disposeしない。添付画像にも同じビューを使う。
        using var encoder = context.BeginRenderPass(new GraphicsStageRenderPassDesc
        {
            ColorAttachments = [new GraphicsStageColorAttachmentDesc
            {
                Texture = target, ViewDesc = view,
                LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store,
                ClearValue = new ClearColor(0, 0, 0, 1),
            }],
        });
        // usingによってこの描画スコープを終了してから部品を抜ける。
        return new ImagePayload(target, value.Multiplier);
    });
var clearPipeline = new GraphicsPipelineTemplateBuilder();
var source = clearPipeline.Input(inputStage);
var cleared = clearPipeline.Stage("clear", source, clear);
using var template = clearPipeline.Compile<ImageFrame, ImagePayload>(cleared);
parent.Invoke(template, new ImageFrame(frameTexture, initialState, initialScope, 1));
// Compile、RecordAsync、送信とGPU完了待ちは冒頭の利用例に従う。
```

この部品は画像全体を消去するため`discard: true`を宣言できる。部分描画だけの部品はこの宣言を流用しない。`LoadOp.Load`へ変える場合は`ReadWrite`と`ColorRead`も宣言し、読取りのない契約は記録時に拒否する。

上の部品本体で次のビューを要求すると、宣言した記述子との不一致を記録時に拒否する。資源の所属だけが一致していても、新しいビュー範囲を追加しない。

```csharp
// contextとtargetは上の記録部品本体の値である。
context.CreateTextureView(target, view with { Dimension = TextureViewDimension.D2Array });
// 宣言外の記述子なのでArgumentExceptionとなり、ビューを確保しない。
```

`BeginRenderPass`は添付画像の所属、状態と実アクセスに対応する同期範囲を検査する。色添付画像の重複、空の添付構成、デバイスの個数制限とビュー範囲も検査する。深度とステンシルは各読込み操作に応じた読取りと、深度ステンシルの書込みを宣言する。

エンコーダーは部品の同期コールバックの中だけで使い、保存しない。一つのスコープを終了してから次の描画か計算を始める。コールバックを抜けると未終了スコープも終了処理を行い、失敗時も元の失敗と解放失敗の両方を保持する。

描画用と計算用のエンコーダーは、その部品の宣言済み参照と準備済み引数だけを選択する。`SetPipeline`、`SetArguments`から描画か`Dispatch`へ進み、記録中に未知の資源や参照を追加しない。CPUの参照確定とパッキングの順序は引き続き既存の契約に従う。

### 準備部品が転送用メモリへ書き込む

非同期CPU部品は`WriteUploadAsync`と`WriteShaderDataUploadAsync`で、宣言済みのUploadメモリへ書き込む。両APIは`ReadOnlyMemory<T>`とキャンセル要求を受け取り、マップした領域やネイティブバッファは返さない。GPUへのコピー命令は後続の同期記録部品に残す。

以下は外部作者が4要素の転送用バッファを作る部品である。挿入先の生成と記録側への接続は省略する。出力の個数とメモリ種別は構築時に固定する。

```csharp
var pipeline = new GraphicsPipelineTemplateBuilder();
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
var inputStage = new GraphicsInputStage<UploadValues, UploadValues>(frameContract);
var source = pipeline.Input(inputStage);
var uploaded = pipeline.StageAsync("upload", source, upload);
using var template = pipeline.Compile<UploadValues, UploadedValues>(uploaded);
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

`Compile(output)`は全部品の契約と接続、返す値を固定するが、それだけで全挿入を観測可能にはしない。`Invoke`の`GraphicsOutputSelection.All`は返却値をルートに選び、`None`は選ばない。外部資源への書き込み、エクスポート、副作用を宣言したCPU部品は、返却値を選ばなくてもルートとして残す。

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

### 宣言量と依存を検査する

静的スキーマでも宣言数は無制限にしない。基準実装の宣言予算を引き継ぎ、資源65536個、部品4096個、アクセス宣言と依存辺それぞれ262144個、型付きのCPU入力フィールド4096個までとする。サンプラー、参照要件と子境界も対応する資源、アクセス、依存と部品の数へ含める。

記録ヘルパー用の画像ビューは全挿入を展開した計画につき4096個までとする。同じ挿入の論理画像と正規化したビュー記述子を組にして重複を除き、別の挿入は別に数える。全宣言の展開と重複除去後に予算を検査し、上限超過は最初のネイティブビューの確保前に拒否する。

宣言のコピー前と、子やアダプターを展開して親へ追加する前に残りの上限を確認する。全挿入を合計した展開後の量、配列長、個数とバイト数には検査付き算術を使い、ネイティブ確保より前に拒否する。子の深さも部品数の上限に含め、明示的なスタックで検査し、APIを経由するファクトリーの再帰と構築コールバックの再入を拒否する。任意のC#本体の停止性までは証明せず、作者はこの検査を通さない再帰や無制限の処理を記述しない。

構築時の自己参照、循環、他の定義の値と既定値を拒否する。最終コンパイルは初期化前の読取りと、生産者のない出力も拒否する。作者や挿入先の追加処理が途中で失敗した場合は、そのビルダーを封鎖し、部分的な定義をコンパイルも挿入もできない状態にする。

依存は型付きデータの辺と、同じ資源への書込み後の読取り、読取り後の書込み、書込み後の書込みから作る。子の返却値が早くできても、親の後続処理は子の全終端の完了を待つ。ここでの依存は既存の単一キューの順序と同期へ変換し、任意の並列記録を追加しない。

一つの生産者の値を複数の部品へ渡すと、その実行では同じ生産者と所有者を共有する。同じテンプレートを二回`Invoke`すると生産者も状態も二組になり、定義の再利用だけで共有実行にはならない。

### RenderGraphの単独利用と明示的な合成を分ける

RenderGraphを単独で使う利用者は、デバイスとネイティブ資源をグラフへ渡してパスとアクセスを宣言する。引数なしの`Compile()`から得た計画へ`Record`か`RecordAsync`を呼び、送信と実完了待ちは呼び出し側が行う。入力部品、契約、共通ビルダーと`Invoke`は単独利用の操作に含めない。

単独経路の資源ハンドル、パス、記録コンテキストとコンパイル結果はRenderGraphの名前空間で所有する。単独操作の引数と戻り値は、描画と計算のエンコーダーや記述子も含め、共通Pipelinesの型を要求しない。型付きバッファとシェーダーデータも同じ境界で扱い、型付き契約を要求する署名は明示的な合成操作へ限定する。

共通パイプラインへ意図的に合成するときも、作者には`RenderGraph`を使う。デバイスなしで作り、記号的な入力とフィールドを宣言してから`CompileToTemplate(inputStage)`を呼ぶ。これは通常の型付きGraphicsテンプレートを返し、呼び出し側が実行ごとのフレームを`Invoke`へ渡す。

コンストラクターで選んだモードは途中で切り替えない。デバイスなしでは`InputTexture`、`InputBuffer`、`InputShaderDataBuffer`と論理フィールドを宣言する。デバイスありではネイティブ資源を`Import`し、記号的入力を追加しない。

モードに合わない入力宣言とコンパイル操作は、作者を変更する前に`InvalidOperationException`で拒否する。`CompileToTemplate(null)`もコンパイルを始める前に拒否し、この事前検査の失敗だけでは作者を閉じない。入力部品と宣言の検査を含むコンパイルを開始した後は、失敗しても作者を閉じて部分的な定義を再利用しない。

以下はモード違反の事前拒否を示す。画像と初期状態の生成は省略する。

```csharp
using var author = new RenderGraph();
try
{
    author.ImportTexture(sourceTexture, sourceState, sourceScope);
}
catch (InvalidOperationException)
{
    // デバイスなしの作者へネイティブ画像は捕捉されず、宣言はまだ可能である。
}
var symbolic = author.InputTexture(description, "source");
// symbolicを入力フィールドへ関連付けてCompileToTemplateへ進む。
```

再利用するテンプレートにはネイティブ取込み値を保存しない。入力部品が明示した取得と投影だけを各`Invoke`で行い、同じテンプレートを異なるフレームへ挿入しても実行値を共有しない。単独計画とテンプレートは、それぞれ生成後に作者から独立して保持できる。

両経路は同じエンジンを使う。単独経路も内部で入力取得と各パスの契約を作り、通常の型付きテンプレートを通常の`Invoke`へ渡して最終コンパイルする。別のグラフ実行器や、共通パイプラインへ命令的なパスを追加する迂回路は設けない。

単独経路の画像出力指定は返却値のルート選択となり、外部書込みとエクスポートの観測可能性は共通契約に従う。バッファの`MarkOutput`はHostReadへの公開も宣言し、別の最終用途には明示的な`ExportBuffer`を使う。最終状態と同期範囲、初期化前の読取り、別のグラフのハンドルと宣言量の検査を保持する。グラフを変更しながら記録したり、実行中に資源宣言を増やしたりしない。記録中に`AppendAsync`を再生してグラフを追加する方法も使わない。

`Compile()`は宣言を閉じ、返された計画は作者の破棄後も独立して保持できる。取込み資源は借用し、計画が所有する一時資源とビューもGPUの実使用終了まで保持する。記録の完了は送信やGPU完了ではなく、単独計画の破棄も使用終了の確認を代行しない。失敗時の開始済み処理の終了、コマンド先行の破棄と解放失敗の再試行は共通の所有権契約に従う。

`GraphicsPipelineTemplateBuilder`と`GraphicsPipelineBuilder`の両方から、命令的なパス追加、資源作成と取り込みを取り除く。後者は`Invoke`、最終`Compile`と実行資源の管理を担い、公開グラフエンジンを兼ねない。グラフハンドルを使う既存の呼び出しはRenderGraph側の宣言へ移す。

アセンブリ間の変換には明示的な内部境界を設ける。`Lumyte.Graphics.Pipelines`が検査付きの内部`GraphicsAdapterLowering`を所有し、`Lumyte.Graphics.RenderGraph`だけを内部境界へアクセスできるアセンブリとして許可する。アダプターは完全な静的宣言を一括で渡し、通常の型付きテンプレートへ変換する。

内部境界も資源の出所、状態、範囲、依存の検査を省略できない。外部部品作者からこの内部境界は使わず、公開する型付き部品APIを使う。非公開メソッドへ別アセンブリから暗黙に到達できることを前提にしない。

合成経路の`TextureField`、`BufferField`、`ShaderDataField`は入力シンボルに対応する論理入力フィールドのメタデータだけを作る。実体の取得は入力部品自身の`GraphicsStageContract`へ宣言する。`CompileToTemplate(inputStage)`は全入力シンボルとの一対一対応を検査し、各パスを自身の契約を持つ記録部品へ変換する。

フィールドの宣言元、入力であること、型、記述子と出所を`CompileToTemplate`で検査する。別のグラフや出力専用のシンボルは拒否する。契約とシンボルの対応もコンパイルしたスナップショットに固定し、実行時に追加したり差し替えたりする別表は設けない。

以下は同じ画像コピーを共通パイプラインへ合成する場合である。単独利用とは別に、作者が型付き入力と入力部品を構築する。画像、デバイス、記述子と初期状態の生成を省略し、契約の構築から実完了待ちまでを示す。

```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.RenderGraph;

using var graph = new RenderGraph();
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
var inputStage = new GraphicsInputStage<CopyFrame, CopyInput>(contract);
using var template = graph.CompileToTemplate(inputStage);
using var parent = new GraphicsPipelineBuilder(device);
parent.Invoke(template, new CopyFrame(sourceTexture, sourceState, sourceScope,
    destinationTexture, destinationState, destinationScope));
using var plan = parent.Compile();
using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
await plan.RecordAsync(commands, cancellationToken);
commands.Finish();
using IGraphicsSubmission submission = device.Queue.Submit([commands]);
await submission.WaitAsync();
// GPU実完了後にsubmission、commands、plan、parent、templateを解放する。
// 外側の所有者は両画像を実完了まで保持する。

sealed record CopyFrame(IGraphicsTexture Source, TextureState SourceState,
    BarrierScope SourceScope, IGraphicsTexture Destination,
    TextureState DestinationState, BarrierScope DestinationScope);
sealed record CopyInput(GraphicsResourceValue<IGraphicsTexture> Source,
    GraphicsResourceValue<IGraphicsTexture> Destination);
```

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
+        // 入力部品は自身の契約を持つ。取得はInvokeごとに行い、入力根は一つだけ。
+        public GraphicsValue<TInput> Input<TFrame, TInput>(GraphicsInputStage<TFrame, TInput> stage);
+        public GraphicsValue<R> Stage<T, R>(string name, GraphicsValue<T> input, GraphicsCpuStage<T, R> stage);
+        public GraphicsValue<R> Stage<T, R>(string name, GraphicsValue<T> input, GraphicsRecordingStage<T, R> stage);
+        public GraphicsValue<R> StageAsync<T, R>(string name, GraphicsValue<T> input, GraphicsAsyncCpuStage<T, R> stage);
+        // 各Factoryは入力shapeを一度だけ特殊化してから接続する。
+        public GraphicsValue<R> Stage<T, R>(string name, GraphicsValue<T> input, GraphicsCpuStageFactory<T, R> stage);
+        public GraphicsValue<R> Stage<T, R>(string name, GraphicsValue<T> input, GraphicsRecordingStageFactory<T, R> stage);
+        public GraphicsValue<R> StageAsync<T, R>(string name, GraphicsValue<T> input, GraphicsAsyncCpuStageFactory<T, R> stage);
+        public GraphicsValue<R> SubPipeline<T, R>(string name, GraphicsValue<T> input, Func<GraphicsSubPipeline<T>, GraphicsValue<R>> define);
+        // 各部品の契約と接続を集約する。入力根とTFrameの不一致を拒否する。
+        public GraphicsPipelineTemplate<TFrame, TOutput> Compile<TFrame, TOutput>(GraphicsValue<TOutput> output);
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
+        // inputProjectionを持つ契約だけから入力部品を構築できる。
+        // validateInputは根の取得前に一度だけ実行し、個数等を検査する。
+        // 通常のStage契約は論理データを接続し、この二つのコールバックを持たない。
+    }
+    public sealed class GraphicsInputStage<TFrame, TInput>
+    {
+        // 純粋な取得と投影だけを許可し、新規確保や観測可能な作用は拒否する。
+        public GraphicsInputStage(GraphicsStageContract<TFrame, TInput> contract);
+        public GraphicsStageContract<TFrame, TInput> Contract { get; }
+    }
+    public sealed class GraphicsCpuStage<T, R>
+    {
+        public GraphicsStageContract<T, R> Contract { get; }
+        public GraphicsCpuStage(GraphicsStageContract<T, R> contract,
+            Func<GraphicsCpuStageContext, T, R> body);
+    }
+    public sealed class GraphicsAsyncCpuStage<T, R>
+    {
+        public GraphicsStageContract<T, R> Contract { get; }
+        public GraphicsAsyncCpuStage(GraphicsStageContract<T, R> contract,
+            Func<GraphicsCpuStageContext, T, CancellationToken, ValueTask<R>> body);
+    }
+    public sealed class GraphicsRecordingStage<T, R>
+    {
+        public GraphicsStageContract<T, R> Contract { get; }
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
+    public sealed record GraphicsStageRenderPassDesc
+    {
+        public string? Label { get; init; }
+        public IReadOnlyList<GraphicsStageColorAttachmentDesc> ColorAttachments { get; init; } = [];
+        public GraphicsStageDepthStencilAttachmentDesc? DepthStencilAttachment { get; init; }
+    }
+    public sealed record GraphicsStageColorAttachmentDesc
+    {
+        public required GraphicsResourceValue<IGraphicsTexture> Texture { get; init; }
+        public TextureViewDesc? ViewDesc { get; init; }
+        public required AttachmentLoadOp LoadOp { get; init; }
+        public required AttachmentStoreOp StoreOp { get; init; }
+        public ClearColor ClearValue { get; init; }
+    }
+    public sealed record GraphicsStageDepthStencilAttachmentDesc
+    {
+        public required GraphicsResourceValue<IGraphicsTexture> Texture { get; init; }
+        public TextureViewDesc? ViewDesc { get; init; }
+        public AttachmentLoadOp DepthLoadOp { get; init; } = AttachmentLoadOp.Clear;
+        public AttachmentStoreOp DepthStoreOp { get; init; } = AttachmentStoreOp.Store;
+        // 有限の0以上1以下とし、ステンシル値は8ビットへ制限する。
+        public float DepthClearValue { get; init; } = 1;
+        public AttachmentLoadOp StencilLoadOp { get; init; } = AttachmentLoadOp.Clear;
+        public AttachmentStoreOp StencilStoreOp { get; init; } = AttachmentStoreOp.Store;
+        public uint StencilClearValue { get; init; }
+    }
+    public sealed class GraphicsRecordingStageContext
+    {
+        internal GraphicsRecordingStageContext();
+        public IGraphicsCommandBuffer Commands { get; }
+        // 宣言した正確なビュー範囲だけを使う。戻り値は計画からの借用。
+        public IGraphicsTextureView CreateTextureView(GraphicsResourceValue<IGraphicsTexture> texture,
+            TextureViewDesc? description = null);
+        // 同期コールバック内でだけ使い、スコープの重複を拒否する。
+        public GraphicsPipelineRenderEncoder BeginRenderPass(GraphicsStageRenderPassDesc description);
+        public GraphicsPipelineComputeEncoder BeginComputePass(string? label = null);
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
+        // 入力部品、各部品の契約、接続と返却値を検査して集約する。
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

同じ`RenderGraph`の構築モードとコンパイル先を明示する。資源ハンドルとパスは両モードで共通のRenderGraph型を使い、型付き契約と共通実行の型は明示的な合成操作だけへ現れる。以下は基準コミットからの公開差分である。

```diff
 namespace Lumyte.Graphics.RenderGraph
 {
-    public sealed class RenderGraph
+    public sealed partial class RenderGraph : IDisposable
     {
+        // デバイスなしでは記号的入力だけを使い、CompileToTemplateへ進む。
+        public RenderGraph();
+        // デバイスありではネイティブ取込みを使い、Compileへ進む。
+        public RenderGraph(IGraphicDevice device, string name = "render-graph");
-        public GraphicsTemplateTexture CreateTexture(TextureDesc description, string name = "texture");
+        public RenderGraphTexture CreateTexture(TextureDesc description, string name = "texture");
-        public GraphicsTemplateBuffer<T> CreateBuffer<T>(BufferDesc<T> description, string name = "buffer") where T : unmanaged;
+        public RenderGraphBuffer<T> CreateBuffer<T>(BufferDesc<T> description, string name = "buffer") where T : unmanaged;
-        public GraphicsTemplateTexture InputTexture(TextureDesc description, string name = "input");
+        public RenderGraphTexture InputTexture(TextureDesc description, string name = "input");
-        public GraphicsTemplateBuffer<T> InputBuffer<T>(BufferDesc<T> description, string name = "buffer-input") where T : unmanaged;
+        public RenderGraphBuffer<T> InputBuffer<T>(BufferDesc<T> description, string name = "buffer-input") where T : unmanaged;
-        public GraphicsTemplateShaderDataBuffer<T> ShaderDataBuffer<T>(ShaderArtifact artifact,
-            ulong count, string name = "shader-data", bool input = false,
-            MemoryPreference memory = MemoryPreference.Automatic) where T : struct, IShaderArguments;
+        public RenderGraphShaderData<T> CreateShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, string name = "shader-data") where T : struct, IShaderArguments;
+        public RenderGraphShaderData<T> InputShaderDataBuffer<T>(ShaderArtifact artifact, ulong count,
+            string name = "shader-data-input", MemoryPreference memory = MemoryPreference.Automatic) where T : struct, IShaderArguments;
+        // Importはデバイスありのモードだけで許可し、所有権を移さない。
+        public RenderGraphTexture ImportTexture(IGraphicsTexture texture, TextureState state, BarrierScope scope, string name = "input");
+        public RenderGraphBuffer<T> ImportBuffer<T>(IGraphicsBuffer<T> buffer, BarrierScope scope, string name = "buffer-input") where T : unmanaged;
+        public RenderGraphShaderData<T> ImportShaderDataBuffer<T>(IGraphicsShaderDataBuffer<T> buffer,
+            ShaderArtifact artifact, BarrierScope scope, string name = "shader-data-input") where T : struct, IShaderArguments;
-        public GraphicsTemplatePass AddPass(string name, Action<GraphicsTemplateContext> record);
+        public StandaloneRenderGraphPass AddPass(string name, Action<StandaloneRenderGraphContext> record);
-        public GraphicsTemplatePass AddPass<T>(string name, Func<GraphicsTemplatePreparationContext, T> prepare,
-            Action<GraphicsTemplateContext, T> record) where T : class, IDisposable;
-        public GraphicsTemplateParameter<T> Parameter<T>();
-        public void MarkOutput(GraphicsTemplateTexture texture);
+        public void MarkOutput(RenderGraphTexture texture);
+        // バッファ出力はHostReadへの外部公開も宣言する。
+        public void MarkOutput<T>(RenderGraphBuffer<T> buffer) where T : unmanaged;
-        public void ExportTexture(GraphicsTemplateTexture texture, TextureState state, BarrierScope scope);
+        public void ExportTexture(RenderGraphTexture texture, TextureState state, BarrierScope scope);
-        public void ExportBuffer(GraphicsTemplateStorage storage, BarrierScope scope);
+        public void ExportBuffer<T>(RenderGraphBuffer<T> buffer, BarrierScope scope) where T : unmanaged;
+        public void ExportShaderDataBuffer<T>(RenderGraphShaderData<T> buffer, BarrierScope scope) where T : struct, IShaderArguments;
-        public GraphicsPipelineTemplate Compile();
+        // デバイスありの単独計画。内部でも通常の型付き入力部品とInvokeを使う。
+        public CompiledRenderGraph Compile();
+        // デバイスなしの再利用用定義。ネイティブ取込みを捕捉しない。
+        public GraphicsPipelineTemplate<TFrame, RenderGraphOutput> CompileToTemplate<TFrame, TInput>(GraphicsInputStage<TFrame, TInput> inputStage);
+        // 以下の入力フィールドとCompileToTemplateはデバイスなしのモードだけで使う。
+        public GraphicsResourceField<TInput, IGraphicsTexture> TextureField<TInput>(RenderGraphTexture texture,
+            Func<TInput, GraphicsResourceValue<IGraphicsTexture>> read);
+        public GraphicsResourceField<TInput, IGraphicsBuffer<T>> BufferField<TInput, T>(RenderGraphBuffer<T> buffer,
+            Func<TInput, GraphicsResourceValue<IGraphicsBuffer<T>>> read) where T : unmanaged;
+        public GraphicsResourceField<TInput, IGraphicsShaderDataBuffer<T>> ShaderDataField<TInput, T>(RenderGraphShaderData<T> buffer,
+            Func<TInput, GraphicsResourceValue<IGraphicsShaderDataBuffer<T>>> read) where T : struct, IShaderArguments;
+        // 取込み元のネイティブ所有者や生成済み計画を破棄しない。
+        public void Dispose();
     }
+    public sealed class RenderGraphOutput { internal RenderGraphOutput(); }
+    // ハンドルは作者だけが生成する。基底型に公開コンストラクターはない。
+    public abstract class RenderGraphResource { }
+    public sealed class RenderGraphTexture : RenderGraphResource
+    {
+        public TextureDesc Description { get; }
+    }
+    public sealed class RenderGraphBuffer<T> : RenderGraphResource where T : unmanaged
+    {
+        public BufferDesc<T> Description { get; }
+    }
+    public sealed class RenderGraphShaderData<T> : RenderGraphResource where T : struct, IShaderArguments { }
+    public sealed class StandaloneRenderGraphPass
+    {
+        public string Name { get; }
+        public StandaloneRenderGraphPass UseTexture(RenderGraphTexture texture, TextureState state, BarrierScope scope, bool discard = false);
+        public StandaloneRenderGraphPass UseTexture(RenderGraphTexture texture, TextureViewDesc view, TextureState state, BarrierScope scope, bool discard = false);
+        public StandaloneRenderGraphPass UseTextureView(RenderGraphTexture texture, TextureViewDesc view, BarrierScope scope);
+        public StandaloneRenderGraphPass UseBuffer<T>(RenderGraphBuffer<T> buffer, BarrierScope scope, ulong offset = 0, ulong? count = null, bool discard = false) where T : unmanaged;
+        public StandaloneRenderGraphPass UseShaderDataBuffer<T>(RenderGraphShaderData<T> buffer, BarrierScope scope, ulong offset = 0, ulong? count = null, bool discard = false) where T : struct, IShaderArguments;
+        public StandaloneRenderGraphPass UseSampler(SamplerDesc description);
+        public StandaloneRenderGraphPass DependsOn(StandaloneRenderGraphPass pass);
+        public StandaloneRenderGraphPass KeepAlive();
+    }
+    public sealed class StandaloneRenderGraphContext
+    {
+        public IGraphicsCommandBuffer Commands { get; }
+        public IGraphicsTexture GetTexture(RenderGraphTexture texture);
+        public IGraphicsBuffer<T> GetBuffer<T>(RenderGraphBuffer<T> buffer) where T : unmanaged;
+        public IGraphicsShaderDataBuffer<T> GetShaderDataBuffer<T>(RenderGraphShaderData<T> buffer) where T : struct, IShaderArguments;
+        // ビューは宣言した正確な範囲だけから作り、計画から借用する。
+        public IGraphicsTextureView CreateTextureView(RenderGraphTexture texture, TextureViewDesc? description = null);
+    }
+    public sealed class CompiledRenderGraph : IDisposable
+    {
+        public IReadOnlyList<string> PassNames { get; }
+        public IReadOnlyList<string> CulledPassNames { get; }
+        public void Record(IGraphicsCommandBuffer commands);
+        public ValueTask RecordAsync(IGraphicsCommandBuffer commands, CancellationToken cancellationToken = default);
+        public IGraphicsTexture GetTexture(RenderGraphTexture texture);
+        public IGraphicsBuffer<T> GetBuffer<T>(RenderGraphBuffer<T> buffer) where T : unmanaged;
+        public IGraphicsShaderDataBuffer<T> GetShaderDataBuffer<T>(RenderGraphShaderData<T> buffer) where T : struct, IShaderArguments;
+        public TextureState GetFinalTextureState(RenderGraphTexture texture);
+        public BarrierScope GetFinalScope(RenderGraphTexture texture);
+        public BarrierScope GetFinalScope<T>(RenderGraphBuffer<T> buffer) where T : unmanaged;
+        public BarrierScope GetFinalScope<T>(RenderGraphShaderData<T> buffer) where T : struct, IShaderArguments;
+        // 呼び出し側はコマンドを先に破棄し、GPU実使用終了まで計画を保持する。
+        public void Dispose();
+    }

+    // 明示的な合成でだけ、同じ作者ハンドルから挿入先の資源を投影する。
+    public static class RenderGraphTemplateInstanceExtensions
+    {
+        public static GraphicsPipelineTexture Texture(this GraphicsPipelineTemplateInstance instance, RenderGraphTexture texture);
+        public static GraphicsPipelineBuffer<T> Buffer<T>(this GraphicsPipelineTemplateInstance instance, RenderGraphBuffer<T> buffer) where T : unmanaged;
+        public static GraphicsPipelineShaderDataBuffer<T> ShaderDataBuffer<T>(this GraphicsPipelineTemplateInstance instance, RenderGraphShaderData<T> buffer) where T : struct, IShaderArguments;
+    }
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
+            GraphicsAdapterDeclaration<TInput, TOutput> declaration, GraphicsInputStage<TFrame, TInput> inputStage);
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

- **単独RenderGraphにも共通パイプラインの構築を要求する案**: 合成経路は一つになるが、グラフだけを使う利用者にも入力部品と挿入の知識を要求する。公開の利用境界を分け、内部の実行基盤を共有する。
- **テンプレート全体へ一つの契約を渡す案**: 全体の入口はまとめられるが、部品自身が持つ契約と接続の集約を区別しにくい。入力取得も独立した入力部品へ属させる。
- **パス追加をStageへ改名する案**: 移行量は少ないが、命令的なグラフ宣言と部品の型付き接続を区別できない。
- **準備専用の公開ビルダーを分ける案**: CPU準備をまとめられるが、部品作者が二種類の接続と境界を管理することになる。
- **レンダラー全体を一つの非同期処理で包む案**: 接続は少なく済むが、資源の出所、部品の差し替え、準備と描画の境界が隠れる。
- **準備済み資源を定義へ保存する案**: 既存の準備を使えるが、別の実行の資源を持ち越してしまう。
- **準備を実行の外で終える案**: 既存APIに近いが、同じ実行でキャンセルと開始済み処理の完了待ちを管理できない。

型付きの接続へ静的なGraphicsメタデータを結び付ける方法を採用する。能力の異なるコンテキストを使い、準備と描画の終了管理は共通の実行基盤へ任せる。

## 結果と影響

利用者はCPU準備とGPU記録を同じGraphicsテンプレートへ接続できる。RenderGraphだけを使う利用者はグラフと記録計画だけを操作し、明示的に合成するときだけ共通パイプラインの型を扱う。部品作者はスキーマと型付き処理を構成し、全挿入を展開した後に不要な準備と描画を除去する。

追加責務と互換性への影響は以下のとおりである。

- 部品構成や資源の構造を変える場合は再コンパイルする。
- 実行ごとの画像、描画先、シェーダーと所有者を、凍結した契約に従う型付き入力で渡す。
- 外部部品作者は資源の出所とアクセスを宣言し、隠れた捕捉を避ける。
- GPUの使用終了を確認してから資源を解放する。
- パイプライン上の命令的な資源宣言は破壊的に変更し、RenderGraphアダプターの宣言へ移す。
- 任意の旧コールバックと、静的スキーマを提供しないカスタム方式は互換経路で使う。

対象は静的スキーマと単一キューの記録である。一般のCPU関数からGPU依存を推測せず、実行時に増える資源構造や自動送信、暗黙のホスト読戻しは扱わない。

受け入れ条件として、入力部品を含む各部品の契約の集約、フレーム型と入力根の検査、取得関数の一度だけの評価、明示したコピーと借用の区別、複数実行の資源分離、出所の誤接続の拒否、子境界での対応の維持を確認する。不要な準備の抑止と、観測可能なCPU作用や外部書込みの保持も検証する。固定参照とパッキングの順序、キャンセル、元例外、部分構築、解放の再試行を確認する。

外部アセンブリからRenderGraphとAbstractionsだけを使う単独コピーと描画を検証し、単独操作とその戻り値から使う署名へ共通Pipelinesの型が漏れないことを確認する。単独経路も同じ型付き実行基盤を使い、出力のカリング、最終状態と寿命の規則を保持することを検証する。モード違反の事前拒否、コンパイル開始後の封鎖と、テンプレートの複数フレームでの実行値の分離も検証する。

外部の部品作者が公開コンストラクターだけで契約と添付画像の記録部品を構築できることも確認する。宣言外ビューの拒否、ビューの重複除去と予算、添付画像の読込み、スコープの重複と失敗時の終了、宣言済み引数による描画と計算を検証する。

NativeAOTでは単独RenderGraphと明示的な合成の両方で画像コピーの実送信と画素の読戻しを行う。ソフトウェアGPUでの確認を、実ハードウェアや全バックエンドでの保証に置き換えない。
