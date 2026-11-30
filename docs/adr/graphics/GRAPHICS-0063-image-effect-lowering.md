# ADR-GRAPHICS-0063: 画像効果の領域解析と単一Lowerを共通計画へ接続する

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`
- 変更関係: 一部変更
- 変更元: [GRAPHICS-0017](GRAPHICS-0017-image-effects.md#決定)の定義とRenderGraphへの変換。
- 変更対象: Graph依存AppendPassesと分散ownerをAnalyze/Lowerへ置換する。
- 継続する判断: 不変効果、入力数、領域・色の意味。

## 背景

画像効果の作者は、基準コミットのsrc/Graphics/Lumyte.Graphics.ImageEffects/ImageEffectDefinition.csのAppendPassesでRenderGraphへ依存し、EffectPreparationContextで資源を保持している。入口ごとに同じ効果を再実装せず、領域・色の意味を維持して共通GPU計画へ渡したい。

## 決定

副作用のないAnalyzeで要求領域と予算を収束させ、その結果を各instance一回のLowerで共通passへ宣言する。効果は固定kernel構成を選ぶが、独立allocator・table・送信器を持たない。

### 利用者の変更前・変更後

画像効果作者は、Graphへのpass追加と資源保持から、解析と共通宣言だけの実装へ移行する。変更前は基準コミットの src/Graphics/Lumyte.Graphics.ImageEffects/ImageEffectDefinition.cs の作者実装境界である。

~~~csharp
// 変更前：基準コードの抽象メンバー。
public abstract EffectImage AppendPasses(EffectPreparationContext context,
    Lumyte.Graphics.RenderGraph.RenderGraph plan, ReadOnlySpan<EffectImage> inputs);
~~~

変更後の作者実装は「効果の解析と一回のLower」のTintEffectで示す。呼出し側も、次の提案APIで型付きDAGを同じframeへ宣言する。

~~~csharp
using Lumyte.Pipelines;
using Lumyte.Graphics.Planning;
using Lumyte.Graphics.ImageEffects;

var g = new PipelineTemplateBuilder<IGraphicsStageContext, Device<ImageSchema>>(pipelineBudget, inputDescription);
var blurred = g.Input.Then(Effects.Stage(new GaussianBlurEffect(3, 3)));
var template = g.Build(blurred);
var contexts = new GraphicsContextFactory(frame);
// inputは同frameへimport済みDevice<ImageSchema>宣言。
var result = template.Declare(frame.Plan, contexts, frame.Plan.Input(input));
frame.Plan.Export(result);
var executable = await frame.CompileAsync(ct);
using var preparedRun = await executable.PrepareAsync(ct);
using var completed = await executable.ExecuteAsync(preparedRun, ct);
completed.Dispose();
preparedRun.Dispose();
await executable.RetireAsync();
frame.Dispose(); // Compile成功後は非所有。回収はplanが担当。
contexts.Dispose(); // 失敗時はdrain・回収まで保持する。
~~~

session、shader、入力の独立使用lease、有限予算、GraphicsExecutionModuleの登録と開始・固定owner pumpは初期化済みとする。Deviceは画素ではなく配置とproducer依存であり、借用allocationの所有権を移さない。同期Disposeは暗黙待機しない。二画像合成はsource、backdrop順の二入力Stageであり単項Thenへ接続できない。

### 効果の解析と一回のLower

要求領域を解析して収束させた後、確定した各効果instanceを一回だけ共通passへLowerする。

- **freezeと解析**: TemplateBuilder.Buildが意味論宣言と不変Describe解析のsnapshotを作る。CompileAsyncは初期CPU producerの有限recipeを固定し、出力要求からbounds・必要入力ROI・色・sample・resolveを解析する。
- **共有**: 同contextの共有nodeは要求ROIをunionする。異contextや別ROIへ分ける場合はinstanceと予算を先に固定する。Lower後はGPU実行構造をfreezeする。
- **解析の制約**: Analyzeは副作用・資源確保なしで要求収束まで繰り返せる。一つのLower実装を共有することと、各invocationで一回だけLowerすることを区別する。Lower後にROIを変えて再展開しない。
- **画像の情報**: PlanImageは全論理bounds、格納ROI、pixel原点と写像、format/view、color/alpha、内容versionを保持する。UnknownをEmptyにせず有限target全域へ保守化し、blur halo、filter領域、maskのalpha/輝度を区別する。
- **解析結果**: 出力領域、必要入力領域、入力damageからの出力damage、色変換、予算を含める。0入力generatorの色semanticはcontextへ明示し、入口で暗黙に変えない。
- **算法の選択**: 固定shaderとpass構成は効果が選ぶ。runtimeは暗黙のshader融合や算法fallbackを行わない。

効果作者はAppendPassesを、解析と宣言だけを行うAnalyze/Lowerへ置き換える。

- **型の接続**: kernelとfield tokenはartifactの型付きABIへ結び付ける。
- **不変設定**: sampler・render state・color形式はkernelのdescriptorへ明示する。

~~~csharp
using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Planning;
public sealed record TintEffect(Vector4 Scale,
    RasterKernel<TintArguments> Kernel, SamplerHandle Sampler) : UnaryImageEffectDefinition
{
    public override EffectAnalysis Analyze(EffectInputs inputs, ImageRegion requested)
        => EffectAnalysis.Preserve(inputs.Single, requested);

    public override PlanImage Lower(EffectLoweringContext context,
        ReadOnlySpan<PlanImage> inputs, EffectAnalysis analysis)
    {
        var pass = context.Raster("tint", Kernel);
        var arguments = pass.Arguments()
            .Bind(TintFields.Source, pass.Sample(inputs[0]))
            .Bind(TintFields.Sampler, pass.Sampler(Sampler))
            .Set(TintFields.Scale, Scale);
        PlanImage output = pass.ColorOutput(analysis.Output, AttachmentLoadOp.Clear);
        pass.Draw(arguments, vertexCount: 3);
        return output;
    }
}
~~~

このLower一つを全ての入口から使用する。

- **省略**: TintArguments・TintFieldsとkernel/samplerの初期登録を省略する。
- **責務の境界**: Lowerはnative table・資源allocation・GPU参照・送信を操作しない。

### 契約と API 差分

以下は固定基準コミットに対する提案宣言であり、基準実装の機能とは扱わない。既存wire ABIと借用allocationの所有権は維持し、呼出し側も新しい宣言・所有契約へ移行する。

~~~diff
 namespace Lumyte.Graphics.ImageEffects
 {
     public abstract record ImageEffectDefinition
     {
         public abstract int InputCount { get; }
-        public abstract EffectPixelRect GetOutputBounds(ReadOnlySpan<EffectPixelRect> inputs);
-        public abstract EffectPixelRect GetRequiredInputBounds(int inputIndex, EffectPixelRect output);
-        public virtual EffectColorSemantic GetOutputColorSemantic(EffectColorSemantic input);
-        public abstract EffectImage AppendPasses(EffectPreparationContext context,
-            RenderGraph plan, ReadOnlySpan<EffectImage> inputs);
+        // 副作用/確保なし。入力数・色・領域不一致を拒否し、必要ROIと予算を返す。
+        public abstract EffectAnalysis Analyze(EffectInputs inputs, ImageRegion requested);
+        // 確定解析後に一回だけ宣言する。独立owner、table作成、送信は禁止。
+        public abstract PlanImage Lower(EffectLoweringContext context,
+            ReadOnlySpan<PlanImage> inputs, EffectAnalysis analysis);
     }
+    // arityを型に固定。基底型を受ける単項Stage/AppendEffect overloadは置かない。
+    public abstract record UnaryImageEffectDefinition : ImageEffectDefinition
+    { public sealed override int InputCount => 1; }
+    public abstract record BinaryImageEffectDefinition : ImageEffectDefinition
+    { public sealed override int InputCount => 2; }
+    // GaussianBlurEffect/TintEffectはUnary、CompositeEffectはBinaryを継承する。
-    public sealed class EffectPreparationContext : IRenderGraphLifetime
-    {
-        public IGraphicDevice Device { get; }
-        public void Own(IDisposable resource);
-    }
-    public readonly record struct EffectImage(RenderGraphTexture Texture,
-        EffectPixelRect Bounds, EffectColorSemantic ColorSemantic);
+    public sealed class EffectLoweringContext
+    {
+        // 共通builderの制限view。native資源や独立ownerを公開しない。
+        public RasterPlanPass<TArguments> Raster<TArguments>(string name, RasterKernel<TArguments> kernel)
+            where TArguments : struct;
+    }
+    public static class Effects
+    {
+        public static IStage<IGraphicsStageContext, Device<ImageSchema>, Device<ImageSchema>> Stage(UnaryImageEffectDefinition effect);
+        // 第1入力source、第2入力backdrop。Thenの単項overloadでは受けられない。
+        public static IStage<IGraphicsStageContext, Device<ImageSchema>, Device<ImageSchema>, Device<ImageSchema>> Stage(BinaryImageEffectDefinition effect);
+    }
 }
~~~

- **効果の移行**: ImageEffectGraphは不変意味論DAGとして保持するが実行器やownerにしない。ImageEffectSubgraph、EffectImageとGraph依存AppendPassesを解析と共通Lowerへ移し、分散所有を残さない。
- **[GRAPHICS-0017](GRAPHICS-0017-image-effects.md#決定)の「定義とRenderGraphへの変換」「エフェクト自身に固定のパス実装を持たせる」「資源宣言・所有権・失敗」**
  - **変更**: Graph依存AppendPassesとEffectPreparationContextを解析・単一Lowerへ置換する。
  - **維持**: 画像効果の再利用、領域・色・入力数、不変パラメーター。

## 検討した代替案

- 効果へGraph用Appendとpipeline用Encodeを実装する: shaderを共有しても領域・引数・useと所有が二重になる。単一Lowerを選ぶ。
- 全効果を自動でshader融合する: pass削減の余地はあるが、色・resolve・clip・filter順序と精度の別判断になる。本判断では明示構成を使う。

## 結果と影響

副作用のないAnalyzeで要求領域と予算を収束させ、その結果を各instance一回のLowerで共通passへ宣言する。効果は固定kernel構成を選ぶが、独立allocator・table・送信器を持たない。

- **構造の受入条件**: Graph・typed構築・2D・単独実行が同じ効果のLower/kernel recipeを使い、効果ごとの別recordを持たない。2D→effect→composite→3D/postprocessが共通計画に見え、dead taskはallocation/table/uploadを作らない。
