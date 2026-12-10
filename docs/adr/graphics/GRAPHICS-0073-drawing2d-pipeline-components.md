# ADR-GRAPHICS-0073: 2Dの準備と描画を型付きパイプラインへ統合する

- 状態: 採用
- 日付: 2026-12-04
- 基準コミット: `ebbae542bdffd077b2844b00e21f8e636595ce6f`
- 変更関係: 一部変更
- 変更元: [GRAPHICS-0022の準備と実行](GRAPHICS-0022-2d-render-graph-layers.md#記録準備実行の三段階)
- 変更対象: 組込み2D描画の準備、親グラフへの展開、実行ごとの資源保持
- 継続する判断: レイヤーと背景効果の合成規則、直接描画と既存拡張の接続

## 背景

2D描画の利用者は処理方式を選び、毎回の描画コマンドを共通のGPU実行へ追加する。基準時点の`Append2D`は、コマンドと描画先を持つレンダラーから非同期準備を先に実行する。処理方式と今回の描画内容が結び付くため、方針を共有しながら異なるコマンド列を挿入する境界が必要である。

比較元は基準コミットの`src/Graphics/Lumyte.Graphics.Drawing2D.RenderGraph/Drawing2DRenderGraphExtensions.cs`の`Append2D`と、同ディレクトリの`RenderGraphRenderer2D`である。[GRAPHICS-0072の決定](GRAPHICS-0072-image-effect-pipelines.md#決定)に従い、資源管理と画像効果には共通のGraphics部品を使う。

## 決定

複数の方針ビルダーから共通の`DrawingRenderer2D`を構築する。ビルダーは処理方式と部品の選択規則を設定し、Rendererは`AppendTo`で渡された今回のコマンド列を解析して部品へ展開する。非同期の準備から転送と描画までを、挿入先の同じ実行で管理する。

### 利用者の変更前・変更後

変更前はコマンドと描画先を持つレンダラーを`Append2D`へ渡す。以下は基準時点のAPIであり、レンダラー、親グラフとコマンドバッファの生成を省略する。

```csharp
using PreparedDrawingPasses2D prepared = await parent.Append2D(renderer);
using CompiledGraphicsPipeline plan = parent.Compile();
plan.Record(commands);
// 呼び出し側がFinish、Submit、GPU完了待ちを行う。
// commands、plan、preparedの順に解放する。
```

変更後は以下の提案APIを使う。デバイス、今回の`list`、描画先の画像とその記述子、初期状態の生成を省略する。Rendererの構築には描画コマンドを渡さない。

```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;

using DrawingRenderer2D renderer =
    new StandardDrawingPipelineBuilder2D().Build(device.Caps);
using var resources = new DrawingPipelineResources2D(device);
var target = new DrawingTarget2D
{
    Description = description,
    Image = new DrawingTextureInput2D(targetTexture, initialState, initialScope),
    LoadOp = AttachmentLoadOp.Clear,
};
using var pipeline = new GraphicsPipelineBuilder(device);
renderer.AppendTo(pipeline, list, target, resources);
using CompiledGraphicsPipeline plan = pipeline.Compile();
using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
await plan.RecordAsync(commands, cancellationToken);
commands.Finish();
using IGraphicsSubmission submission = device.Queue.Submit([commands]);
await submission.WaitAsync();
// 実完了後にsubmission、commands、plan、pipeline、resources、rendererを解放する。
// targetTextureの外側の所有者も実完了まで保持する。
```

`AppendTo`はコマンドの固定、解析と宣言までを行い、GPUの非同期準備を外側で完了させない。準備の実行は`RecordAsync`へ残す。`Finish`、送信と実完了待ちは引き続き呼び出し側の責務である。

### 方針と今回のコマンド列を分ける

`StandardDrawingPipelineBuilder2D`は標準の組込み描画部品を設定する。`DrawingPipelineBuilder2D`は選択規則と実際の部品コンポーザーを設定する。どちらの`Build(capabilities)`も同じ`DrawingRenderer2D`を返し、コマンド、描画先やフレーム資源を受け取らない。

`Build`は規則の順序を固定し、Rendererは方針と能力の前提だけを保持する。選択関数とコンポーザーは取得したコマンド列を保存せず、外側の可変なコマンドやネイティブ所有者を隠れて捕捉しない。利用者が所有する部品サービスの寿命と、コールバックの直列化は利用者が保証する。

同じRendererへ異なるコマンド列を渡せる。以下は異なる描画先へ二つの列を追加する例であり、コマンド、描画先と挿入先の生成を省略する。

```csharp
renderer.AppendTo(pipeline, firstList, firstTarget, resources);
renderer.AppendTo(pipeline, secondList, secondTarget, resources);
```

各`AppendTo`で必要なコマンドと描画配列を固定し、その呼出しの解析と展開へ使う。取得中に呼び出し側は元のデータを変更しない。方針の再利用から、コマンド依存の解析や準備済みバッファのフレーム間再利用を保証しない。

標準方式の対象は組込みコンパイラーが扱うコマンドと静的な資源構造である。未知のコマンド方式を選択関数だけで自動的に対応させず、対応できない入力は検査で拒否する。直接Rendererと既存のカスタム方式は互換経路に残す。

### コマンド別の選択と列全体の拡張を分ける

`SelectCommand`はコマンドの種類や属性から、対応する部品コンポーザーを登録順の最初の一致で選ぶ。一致する規則がなければ標準方式を使う。同じ部品を選ぶ連続区間を描画順に展開し、レイヤー、背景効果とその合成境界を越えて区間を結合しない。

`Select`は順序付きの列全体を検査し、列を分割する前のコンポーザーを選ぶ。登録順の最初の一致を使い、一致しない場合は標準展開を使う。コンポーザーにも今回の読み取り専用コマンド列を渡すため、選択関数の副作用へ解析結果を隠して受け渡さない。

列全体のコンポーザーが標準展開を使う場合は、その内部の各区間へコマンド別規則を適用する。列全体を扱う別方式では、コンポーザーが順序と資源依存を満たす展開を担う。どちらも単なる描画方式の列挙値ではなく、共通の`Stage`、`StageAsync`、`SubPipeline`で実際の部品を接続する。

以下は外部作者が独自のCPU部品を接続する例である。ログを残す部品なので`Observable`を宣言し、同じ入力スキーマと資源の出所を引き継ぐ。選択関数は規則だけを持ち、Renderer構築時に具体的なコマンドを登録しない。

```csharp
using System;
using System.Linq;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;

static GraphicsValue<DrawInput> TraceInput(
    GraphicsPipelineTemplateBuilder builder, GraphicsValue<DrawInput> input, string label)
{
    var origins = input.Shape.Fields.OfType<GraphicsResourceField>()
        .Select(field => new GraphicsResourceOrigin(field, GraphicsResourceSource.Field(field)))
        .ToArray();
    var contract = new GraphicsStageContract<DrawInput, DrawInput>(
        input.Shape, input.Shape, origins, [], GraphicsStageEffects.Observable);
    var traced = builder.Stage(label, input,
        new GraphicsCpuStage<DrawInput, DrawInput>(contract, (_, value) =>
        {
            Console.WriteLine(label);
            return value;
        }));
    return traced;
}

static GraphicsValue<DrawOutput> ComposeRun(
    GraphicsPipelineTemplateBuilder builder, GraphicsValue<DrawInput> input)
{
    var traced = TraceInput(builder, input, "rect-run");
    var target = DrawingStages.Target(traced);
    var prepared = builder.SubPipeline("prepare", traced, child =>
    {
        var geometry = child.Stage("geometry", child.Input, DrawingStages.BuildGeometry);
        var referenced = child.Stage("references", geometry, DrawingStages.ResolveReferences);
        return child.StageAsync("pack", referenced, DrawingStages.PrepareUploadAsync);
    });
    return builder.SubPipeline("record", prepared, child =>
    {
        var transferred = child.Stage("transfer", child.Input, DrawingStages.Transfer);
        return child.Stage("draw", transferred, DrawingStages.Draw2D(target));
    });
}

using DrawingRenderer2D selected = new DrawingPipelineBuilder2D()
    .SelectCommand(command => command is FillRectCommand2D, ComposeRun)
    .Select(ordered => ordered.Count > 64,
        (builder, input, ordered) =>
            DrawingPipelineBuilder2D.Standard(builder,
                TraceInput(builder, input, $"whole-list-{ordered.Count}")))
    .Build(device.Caps);
// selected.AppendTo(pipeline, list, target, resources)で今回の列を渡す。
```

`rect-run`は選ばれた連続区間ごと、`whole-list`は列全体の展開ごとに接続される。独自部品も資源の出所、アクセス、観測可能な作用と所有権を宣言する。方針コールバックは構築用であり、GPU記録や非同期準備をその場で実行しない。

列全体のコンポーザーは、組込みの`Standard`や`Draw2D`を使わずに結果を構築できる。`DrawOutput`の公開コンストラクターと`Target`を用い、出力フィールドの出所と実際のGPUアクセスを部品契約へ宣言する。返す画像は契約が割り当てた論理画像と一致しなければならず、結果の検査で異なる出所を拒否する。

以下は透明色で初期化する空の描画列だけを扱う独自GPU部品である。`target`は前の例と同じ描画先とし、`LoadOp.Clear`と透明色を指定する。画像生成と所有者の管理は前の利用例に従い、方針にはネイティブ画像ではなく固定の記述だけを保持する。

```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;

static GraphicsValue<DrawOutput> ClearEmptyList(
    GraphicsPipelineTemplateBuilder builder, GraphicsValue<DrawInput> input,
    TextureDesc description)
{
    var targetImage = DrawingStages.Target(input);
    var descriptor = GraphicsResourceDescriptor.Texture(description);
    var output = new GraphicsResourceField<DrawOutput, IGraphicsTexture>(
        "custom.target", descriptor, value => value.Target);
    var view = new TextureViewDesc { MipLevelCount = 1, ArrayLayerCount = 1 };
    var contract = new GraphicsStageContract<DrawInput, DrawOutput>(
        input.Shape, new([output]),
        [new(output, GraphicsResourceSource.Logical(targetImage))],
        [new(output, GraphicsAccessKind.Write, TextureState.ColorAttachment,
            new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite),
            new(view), discard: true)],
        GraphicsStageEffects.None);
    return builder.Stage("custom.clear", input,
        new GraphicsRecordingStage<DrawInput, DrawOutput>(contract, (context, _) =>
        {
            var destination = context.Output(output);
            using GraphicsPipelineRenderEncoder encoder = context.BeginRenderPass(new()
            {
                ColorAttachments = [new()
                {
                    Texture = destination, ViewDesc = view,
                    LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store,
                    ClearValue = new(0, 0, 0, 0),
                }],
            });
            encoder.End();
            return new DrawOutput(destination);
        }));
}

TextureDesc targetDescription = target.Description;
using DrawingRenderer2D custom = new DrawingPipelineBuilder2D()
    .Select(ordered => ordered.Count == 0,
        (builder, input, ordered) => ClearEmptyList(builder, input, targetDescription))
    .Build(device.Caps);
// custom.AppendTo(pipeline, emptyList, target, resources)で独自部品を接続する。
// 記録、Finish、Submit、Waitと解放は通常の利用例と同じ順で行う。
```

この部品は宣言した描画先と正確なビュー範囲だけを使い、Clearによる全書込みを宣言する。空でない列は標準へ戻るため、この例を一般の描画列の実装やCompute最適化とはしない。別方式の作者も同じ公開境界から独自の記録部品を構築し、対応するコマンドの意味と資源契約を満たす責務を負う。

列全体の境界は、複数コマンドを扱うCompute方式を含む部品構成の拡張点とする。標準提供する方式は組込みのラスタライズ部品であり、標準RendererがCompute最適化を行うとはしない。Computeによる結合や並べ替えを実装する部品作者は、描画順、クリップ、効果境界とGPU資源の依存を維持し、独立した期待結果で検証する。

### 今回の資源と内部の部品接続

描画先は`DrawingTarget2D`へ画像、初期状態、同期範囲と描画用の幾何情報をまとめる。`DrawingPipelineResources2D`とnullableな`effectShaders`は各`AppendTo`へ渡す借用サービスとする。内部のテンプレート、フレーム入力と解析オブジェクトを、通常の利用者へ別の管理単位として公開しない。

描画リスト中の画像は解析時の順序に従って内部の有限な資源フィールドへ対応付ける。`imageInput`を省略する場合は、その画像がすでにSampled状態で、FragmentShaderのShaderReadに対応していることを呼び出し側が保証する。異なる初期状態を使う場合は、今回のビューから実体と状態を返す取得関数を渡す。

以下は今回の入力画像がコピー先状態にある場合の例である。各画像はその状態を実際に満たすものとし、画像と所有者の生成を省略する。

```csharp
renderer.AppendTo(pipeline, list, target, resources,
    imageInput: view => new DrawingTextureInput2D(view.Texture,
        TextureState.CopyDestination,
        new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite)));
```

これは入力画像の取得であり、別の資源表を後から登録する操作ではない。画像の記述子、ビュー、出所と別名の不整合は共通の入力検査に従って拒否する。画像、サービスと取得関数の外側の所有者は、GPUの使用終了まで保持する。

各挿入は解析で画像の寸法とビュー、シェーダー引数のABI、必要な資源数を固定する。内部で入力部品と部品ごとの契約を作り、共通の宣言予算を満たしてから同じ実行へ展開する。Rendererはコマンド未束縛の方針であり、今回の資源を一回分だけ保持するRenderGraphの束縛テンプレートとは区別する。内部に入力未束縛の定義を使っても、それをフレーム間の公開キャッシュとして返さない。

標準部品は以下の接続を使う。公開の高度な部品作者も、必要に応じて同じ型付きファクトリーを接続できる。

```text
AppendToでコマンドを固定、解析、方針を選択
  → 入力取得と静的な資源スキーマを固定
  → 同じ共通実行へ新しい部品を展開
      ├─ 準備のSubPipeline
      │    BuildGeometry → ResolveReferences → PrepareUploadAsync
      │                                        PreparedDraw
      └─ 記録のSubPipeline
           Transfer → TransferredDraw → Draw2D → DrawOutput
```

`BuildGeometry`は図形、塗り、クリップ、画像、マスクと転送データの固定スキーマを作る。`ResolveReferences`は今回の固定参照を確定し、`PrepareUploadAsync`はその`ReferencedDraw`からUploadメモリへHostWriteする。参照の確定やホスト上のパッキングで、転送先のGPU内容が初期化されたとは扱わない。

`Transfer`は`PreparedDraw`を受け、転送元のCopyReadと転送先のCopyWriteを宣言してコピーする。`Draw2D`は`TransferredDraw`を受け、転送先のShaderReadと描画先のアクセスを宣言する。`PreparedDraw`を直接`Draw2D`へ渡すことはできず、転送を省いたGPU読取りの検査も弱めない。

準備の失敗やキャンセルでは後続の転送と描画を開始せず、開始済み処理とUploadの終了を待つ。子の全終端の完了と参照確定フェーズの伝播は共通契約を使う。所有者の保持、正常アンマップ後の後始末の完了、失敗した解放の再試行も同じ実行へ統合する。

`AppendTo`のキャンセル要求はコマンド解析と宣言へ適用し、非同期準備のキャンセルは`RecordAsync`へ渡す。`AppendTo`の引数だけで後の記録が自動的にキャンセルされるとはしない。親への追加を始めた後に失敗した場合は、共通契約に従いその親を破棄する。

Rendererの破棄は将来の追加を閉じ、すでに追加した実行や借用資源を破棄しない。実行ごとの画像、固定参照、準備状態を別の呼出しへ持ち越さない。呼び出し側は追加と破棄を直列化し、コマンドバッファ、計画と入力所有者をGPUの実使用終了まで保持する。

### レイヤーと背景効果を合成する

レイヤーは親のクリップを合成時へ遅らせ、効果の後に全体の不透明度を適用する。背景効果は直前の有限な描画先を取得し、元の背景と効果の結果を被覆率で置換する。塗りとクリップを同じ標本位置で評価し、乗算済みアルファと描画順を保つ。

レイヤーの効果には`PipelineEffects`で実際の`ImageEffectPipeline`を渡す。背景の取得、効果、合成の順序を保ち、レイヤーをコマンド別の規則で平坦化しない。以下は記録済みのレイヤー列を同じRendererへ渡す例であり、記録と描画先の生成を省略する。

```csharp
renderer.AppendTo(pipeline, layeredList, target, resources, effectShaders: null);
```

`effectShaders`がnullなら組込み版を使う。外部の`ImageEffectShaders`を渡す場合は、その所有者もGPUの使用終了まで保持する。コマンド別規則を使っても、背景取得と合成のために内部で生成する部品まで任意に置き換える契約にはしない。

任意の親グラフを変更する旧`Effects`コールバックと外部の描画方式は互換経路に残す。新しいRendererへ`Effects`を指定した列を渡すと、宣言を変更する前に拒否する。`Effects`と`PipelineEffects`は同時に指定しない。

`Lumyte.Graphics.Drawing2D.RenderGraph`名前空間と直接Rendererの経路は保持する。ResourceManager参照も互換経路で扱い、未知の拡張を自動で同じ方針Rendererへ受け入れる契約にはしない。

### 公開APIの差分

以下は基準コミットの実装から追加する公開境界である。通常の利用者は共通Renderer、今回のコマンド、描画先とサービスを扱い、2D専用のテンプレートやフレームを扱わない。RendererはBuildからだけ生成し、非公開コンストラクターは省略する。共通Graphics型は再宣言しない。

```diff
 namespace Lumyte.Graphics.Drawing2D.RenderGraph
 {
+    public sealed class StandardDrawingPipelineBuilder2D
+    {
+        public DrawingRenderer2D Build(DeviceCaps capabilities);
+    }
+    public sealed class DrawingPipelineBuilder2D
+    {
+        public DrawingPipelineBuilder2D SelectCommand(Predicate<DrawingCommand2D> matches,
+            Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, GraphicsValue<DrawOutput>> compose);
+        public DrawingPipelineBuilder2D Select(Predicate<IReadOnlyList<DrawingCommand2D>> matches,
+            Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, IReadOnlyList<DrawingCommand2D>, GraphicsValue<DrawOutput>> compose);
+        public DrawingRenderer2D Build(DeviceCaps capabilities);
+        public static GraphicsValue<DrawOutput> Standard(GraphicsPipelineTemplateBuilder builder, GraphicsValue<DrawInput> input);
+    }
+    public sealed class DrawingRenderer2D : IDisposable
+    {
+        public void AppendTo(GraphicsPipelineBuilder pipeline, DrawList2D commands,
+            DrawingTarget2D target, DrawingPipelineResources2D resources,
+            ImageEffectShaders? effectShaders = null,
+            Func<IGraphicsTextureView, DrawingTextureInput2D>? imageInput = null,
+            CancellationToken cancellationToken = default);
+        public void AppendTo(GraphicsPipelineBuilder pipeline, RenderGraphDrawList2D commands,
+            DrawingTarget2D target, DrawingPipelineResources2D resources,
+            ImageEffectShaders? effectShaders = null,
+            Func<IGraphicsTextureView, DrawingTextureInput2D>? imageInput = null,
+            CancellationToken cancellationToken = default);
+        // 将来の追加だけを閉じる。借用資源や追加済みの実行を破棄しない。
+        public void Dispose();
+    }
+    public sealed record DrawingTarget2D : DrawingTargetInfo2D
+    {
+        public required DrawingTextureInput2D Image { get; init; }
+    }
+    public readonly record struct DrawingTextureInput2D(IGraphicsTexture Texture,
+        TextureState InitialState, BarrierScope InitialScope);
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

高度な部品作者には以下の型付き接続を公開する。部品データの非公開メンバーは省略する。通常の`AppendTo`がこれらの実行値を呼び出し側へ管理させることはない。

```diff
 namespace Lumyte.Graphics.Drawing2D.RenderGraph
 {
+    public sealed class DrawInput { /* 非公開メンバーは省略する。 */ }
+    public sealed class GeometryDraw { /* 非公開メンバーは省略する。 */ }
+    public sealed class ReferencedDraw { /* 非公開メンバーは省略する。 */ }
+    public sealed class PreparedDraw { /* 非公開メンバーは省略する。 */ }
+    public sealed class TransferredDraw { /* 非公開メンバーは省略する。 */ }
+    public sealed class DrawOutput
+    {
+        // 部品契約の出力画像を渡す。ネイティブ画像の所有権は移さない。
+        public DrawOutput(GraphicsResourceValue<IGraphicsTexture> target);
+        // 結果の出所検査に使う論理画像。ネイティブ実体は公開しない。
+        public GraphicsResourceValue<IGraphicsTexture> Target { get; }
+    }
+    public static partial class DrawingStages
+    {
+        public static GraphicsResourceValue<IGraphicsTexture> Target(GraphicsValue<DrawInput> input);
+        public static GraphicsCpuStageFactory<DrawInput, GeometryDraw> BuildGeometry { get; }
+        public static GraphicsCpuStageFactory<GeometryDraw, ReferencedDraw> ResolveReferences { get; }
+        public static GraphicsAsyncCpuStageFactory<ReferencedDraw, PreparedDraw> PrepareUploadAsync { get; }
+        public static GraphicsRecordingStageFactory<PreparedDraw, TransferredDraw> Transfer { get; }
+        public static GraphicsRecordingStageFactory<TransferredDraw, DrawOutput> Draw2D(GraphicsResourceValue<IGraphicsTexture> target);
+    }
 }
```

#### 2D専用定義の公開境界を内部へ閉じる

次の差分は基準実装の削除ではなく、内部へ閉じる2D専用の公開案との比較である。部品の実装は内部で使えるが、利用者にテンプレート、入力根とフレームの寿命を管理させる境界は採用しない。基準コミットには存在しない型の公開案を、基準実装から削除した差分とは扱わない。

```diff
 namespace Lumyte.Graphics.Drawing2D.RenderGraph
 {
-    public sealed partial class DrawingPipelineTemplate2D : IDisposable
+    internal sealed partial class DrawingPipelineTemplate2D : IDisposable
     {
         public static DrawingPipelineTemplate2D Compile(DrawList2D list,
             DrawingTargetInfo2D target, DeviceCaps capabilities,
             CancellationToken cancellationToken = default,
             Action<int, IGraphicsTextureView>? inputDiscovered = null);
         public static DrawingPipelineTemplate2D Compile(RenderGraphDrawList2D list,
             DrawingTargetInfo2D target, DeviceCaps capabilities,
             CancellationToken cancellationToken = default,
             Action<int, IGraphicsTextureView>? inputDiscovered = null);
         public GraphicsPipelineTemplate<DrawingFrameInput2D, DrawOutput> Template { get; }
         public GraphicsInputStage<DrawingFrameInput2D, DrawInput> InputStage { get; }
         public static GraphicsValue<DrawOutput> Declare(GraphicsPipelineTemplateBuilder builder, GraphicsValue<DrawInput> input);
         public void Dispose();
     }
-    public sealed record DrawingFrameInput2D
+    internal sealed record DrawingFrameInput2D
     {
         public DrawingFrameInput2D(DrawingTextureInput2D target,
             IReadOnlyList<DrawingTextureInput2D> textures,
             DrawingPipelineResources2D resources, ImageEffectShaders? effectShaders = null);
         public DrawingTextureInput2D Target { get; }
         public IReadOnlyList<DrawingTextureInput2D> Textures { get; }
         public DrawingPipelineResources2D Resources { get; }
         public ImageEffectShaders? EffectShaders { get; }
     }
     public static partial class DrawingStages
     {
-        public static GraphicsInputStage<DrawingFrameInput2D, DrawInput> InputStage(
+        internal static GraphicsInputStage<DrawingFrameInput2D, DrawInput> InputStage(
             DrawList2D list, DrawingTargetInfo2D target, DeviceCaps capabilities,
             CancellationToken cancellationToken = default,
             Action<int, IGraphicsTextureView>? inputDiscovered = null);
-        public static GraphicsInputStage<DrawingFrameInput2D, DrawInput> InputStage(
+        internal static GraphicsInputStage<DrawingFrameInput2D, DrawInput> InputStage(
             RenderGraphDrawList2D list, DrawingTargetInfo2D target, DeviceCaps capabilities,
             CancellationToken cancellationToken = default,
-            Action<int, IGraphicsTextureView>? inputDiscovered = null);
+            Action<int, IGraphicsTextureView>? inputDiscovered = null,
+            Func<DrawingCommand2D, Func<GraphicsPipelineTemplateBuilder,
+                GraphicsValue<DrawInput>, GraphicsValue<DrawOutput>>>? select = null);
     }
 }
```

## 検討した代替案

処理方針と今回の描画を分ける方法を比較した。

- **コマンドを受け取るビルダーからRendererを作る案**: 描画内容を早く固定できるが、同じ方針へ別の列を渡すたびに構築し直す必要がある。
- **2D専用テンプレートとフレームを通常の公開APIにする案**: 共通テンプレートへの対応は直接的だが、利用者に独立した定義、入力根と資源の対応管理を要求する。
- **描画方式を列挙値だけで選ぶ案**: 選択は単純になるが、外部作者が実際の型付き部品を構成できず、列全体の別方式も追加できない。
- **コマンド別に分割する拡張だけを用意する案**: 個別の方式は選べるが、列全体を見る処理へ層と背景の境界を含めた判断を渡せない。

方針ビルダーと共通Rendererを採用し、コマンド別と列全体の部品構成を区別する。準備と記録の実行管理は共通基盤へ任せ、Renderer専用の実行器を追加しない。

## 結果と影響

利用者は同じRendererへ毎回のコマンドと描画先を渡せる。通常の利用では2D専用のテンプレートやフレームを管理せず、同じ共通実行へ描画と画像効果を追加できる。部品作者には選択規則、資源の静的な契約と境界を正しく構成する責務が生じる。

追加責務と互換性への影響は以下のとおりである。

- コマンド依存の解析と部品の展開は毎回の`AppendTo`で行う。
- 入力画像と描画先の実際の初期状態、同期範囲と所有者を今回の呼出しへ渡す。
- 画像、描画サービスと効果のシェーダー所有者をGPUの使用終了まで保持する。
- 選択関数とコンポーザーはコマンド列を保持せず、可変なフレーム状態を方針へ保存しない。
- 旧`Effects`、直接Rendererと静的スキーマを持たないカスタム方式は互換経路で使う。

同じRendererへ異なるコマンド列を渡し、解析、資源と準備状態が分離することを検証する。標準ビルダーと設定可能なビルダーが同じRenderer型を返し、通常の公開署名から2D専用フレームとテンプレートが漏れないことも確認する。

外部アセンブリから、コマンド別の型付き部品と列全体のコンポーザーを構築する。組込みの描画部品を使わない記録部品で`DrawOutput`を生成し、期待画素と出力画像の出所を検証する。種類と属性による最初の一致、標準へのフォールバック、連続区間の分割と列全体を渡す境界を検証する。構造境界を越えた結合、描画順の変更や未知の方式への暗黙の切替えを許可しない。

準備、参照確定、パッキング、転送と描画の順序を検証し、失敗とキャンセルでは開始済み処理とUploadを終了させる。転送を省いたGPU読取りの拒否、不要な準備のカリング、宣言予算の拒否、画像の出所と状態の検査、所有者の退役と失敗した解放の再試行も確認する。Append時のキャンセルと記録時のキャンセルは別々に検証する。

レイヤーと背景効果は直接描画との比較と独立した期待画素で検証する。クリップ、乗算済みアルファ、不透明度、順序、画像状態の取得と効果シェーダーの選択を含める。Compute方式の最適化を主張する場合は、実際のCompute記録、対象コマンドとバックエンド、期待画素と順序保証を別途検証し、標準ラスタライズの結果で代用しない。
