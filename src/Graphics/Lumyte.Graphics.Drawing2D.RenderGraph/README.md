# Lumyte.Graphics.Drawing2D.RenderGraph

組込み2D描画、レイヤー、背景効果を共通Graphicsの型付き部品として接続します。
通常描画は下位パッケージDrawing2DのCanvas2D・Renderer2Dから直接記録することもできます。

## 再利用する型付き定義

```csharp
using var drawing = DrawingPipelineTemplate2D.Compile(list, targetInfo, device.Caps);
using var resources = new DrawingPipelineResources2D(device);
var frame = new DrawingFrameInput2D(
    new DrawingTextureInput2D(targetTexture, initialState, initialScope),
    frameTextures, resources, effectShaders: null);
using var execution = new GraphicsPipelineBuilder(device);
execution.Invoke(drawing.Template, frame);
using CompiledGraphicsPipeline plan = execution.Compile();
using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
await plan.RecordAsync(commands, cancellationToken);
commands.Finish();
using IGraphicsSubmission submission = device.Queue.Submit([commands]);
await submission.WaitAsync();
```

`Compile`は元のDrawListと静的な資源スキーマをコピーし、ネイティブ画像やシェーダー所有者を定義に保存しません。
別フレームでは同じ定義に新しい型付きframeを渡します。具体的な取込みを一回だけ保持するRenderGraphの束縛テンプレートとは異なります。
入力画像はCompile時の`inputDiscovered`と同じ順序・個数で渡し、画像の初期状態とscopeも明示します。
画像、サービスと外部EffectShadersの所有者は実GPU完了まで保持します。Finish、Submit、完了待ちは呼出元の責任です。

## 部品を接続する

```csharp
var author = new GraphicsPipelineTemplateBuilder();
var input = author.Input(DrawingStages.InputStage(list, targetInfo, device.Caps));
var target = DrawingStages.Target(input);
var prepared = author.SubPipeline("prepare", input, child =>
{
    var geometry = child.Stage("geometry", child.Input, DrawingStages.BuildGeometry);
    var references = child.Stage("references", geometry, DrawingStages.ResolveReferences);
    return child.StageAsync("pack", references, DrawingStages.PrepareUploadAsync);
});
var output = author.SubPipeline("record", prepared, child =>
{
    var transferred = child.Stage("transfer", child.Input, DrawingStages.Transfer);
    return child.Stage("draw", transferred, DrawingStages.Draw2D(target));
});
using var template = author.Compile<DrawingFrameInput2D, DrawOutput>(output);
```

各部品は自身のStageContractを持ちます。図形の宣言、固定参照の確定、追跡付き非同期Upload書込み、CopyWrite転送、ShaderRead描画は別の型付き境界です。
CPU上の参照取得だけではGPUデータを初期化しません。転送を省いたGPU読取りは共通の検査で拒否します。
`DrawingPipelineTemplate2D.Declare(author, input)`は同じ部品構成をまとめて接続します。
再利用する解析専用ハンドル、準備専用builder、引数辞書、公開AddPassを使う経路はありません。

レイヤーと背景効果は`RenderGraphCanvas2D`に記録し、`LayerOptions2D.PipelineEffects`または`BackdropEffectOptions2D.PipelineEffects`にImageEffectPipelineを指定します。
クリップ、描画順序、premultiplied alphaと一度だけ適用するレイヤーopacityを保ち、ImageEffectsの実際の型付き部品を同じauthorへ合成します。

## 明示的な互換adapter

任意の旧`Effects`callback、custom strategy、Resources管理の既存入口は`RenderGraphRenderer2D`と`Append2D`に残します。
この互換入口と組込みの再利用テンプレートは区別します。新しい定義で旧callbackを指定すると、ネイティブ準備前に拒否します。
RenderGraph名前空間の通常の具体的なImport/Create/AddPassと`CompileToTemplate()`は、共通engineの別の作者入口として引き続き利用できます。
2Dの再利用定義へ束縛済みRenderGraphを閉じ込めたり、RenderGraphへ抽象入力slotを追加したりしません。

詳細な契約は[GRAPHICS-0073](../../../docs/adr/graphics/GRAPHICS-0073-drawing2d-pipeline-components.md)と
[GRAPHICS-0074](../../../docs/adr/graphics/GRAPHICS-0074-contract-based-graphics-pipelines.md)を参照してください。
