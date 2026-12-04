# Lumyte.Graphics.Drawing2D.RenderGraph

RenderGraphCanvas2Dはレイヤーと背景効果を記録します。組込み描画は`DrawingPipelineTemplate2D.Compile`でGraphics専用テンプレートへ解析し、共通builderの`Invoke`へ展開します。
通常描画は別パッケージDrawing2DのCanvas2D・Renderer2Dで直接記録できます。

## テンプレートと同一runの準備・描画

`DrawingPipelineAnalysis2D.Analyze(list, targetInfo, device.Caps)`はCPU描画streamと画像schemaを切り離します。
`DrawingPipelineTemplate2D.Compile(analysis)`の`Template`を通常の`GraphicsPipelineBuilder.Invoke`へ挿入し、
`Target`と`Textures`に今回のgraphのhandle、`Resources`に今回の`DrawingPipelineResources2D`を渡します。
`plan.RecordAsync(commands, token)`は同じcompiled runで非同期準備の子境界から同期描画の子境界へ進みます。
Finish／Submit／実完了待ちは呼出元の責任です。

準備部品は`GraphicsPreparationPipelineBuilder<T>`のStage／StageAsync／SubPipelineで記述し、
GraphicsテンプレートのAddPassへ型付き入力と同期記録を結び付けます。
共有宣言には`DrawingPipelineTemplate2D.Declare`を使います。
layer／backdropの新経路は`PipelineEffects`へ`ImageEffectPipeline`を渡し、任意の旧`Effects`callbackとは区別します。
layer記録をCompileした場合は`EffectShaders`も必須引数です。組込み版でも
`arguments.Set(drawing.EffectShaders!, null)`と明示し、外部shader ownerを渡す場合はGPU退役まで保持します。
定義はgeometry・描画内容・資源schemaで特殊化し、構造変更時には再解析します。

具体的なコード、資源寿命、コンパイル後の構造は
[GRAPHICS-0073](../../../docs/adr/graphics/GRAPHICS-0073-drawing2d-pipeline-components.md)に記載しています。

## 互換adapter経路

以下は任意のcallbackやcustom strategy向けに残す旧準備経路です。再利用テンプレートの実行例ではありません。

```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using RenderGraphBuilder = Lumyte.Graphics.Pipelines.GraphicsPipelineBuilder;

var canvas = new RenderGraphCanvas2D();
canvas.Begin();
canvas.BeginLayer(new LayerOptions2D
{
    ContentBounds = new Rect2D(20, 20, 200, 100),
    Effects = graph => graph.AppendGaussianBlur(graph.Source, 3, 3),
    Opacity = 0.8f,
});
canvas.FillRoundedRect(new Rect2D(40, 40, 100, 50), 8, new SRgba<float>(1, 0, 0, 1));
canvas.EndLayer();
RenderGraphDrawList2D list = canvas.End();

var parent = new RenderGraphBuilder(device, "frame");
var description = new TextureDesc
{
    Width = 512,
    Height = 256,
    Format = TextureFormat.Rgba16Float,
    Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled,
};
var target = new RenderTargetBinding2D
{
    Texture = parent.CreateTexture(description, "2d-output"),
    Description = description,
    LoadOp = AttachmentLoadOp.Clear,
};
using var renderer = new RenderGraphRenderer2D(
    DrawingCommandRenderers2D.CreateDefault(), list, target,
    new DrawingGraphBindings2D(parent));
using PreparedDrawingPasses2D drawing = await parent.Append2D(renderer);
parent.MarkOutput(target.Texture);
// 同じparentへ3Dや後処理のpassを追加できる。
using (var plan = parent.Compile())
using (IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new()))
{
    plan.Record(commands);
    commands.Finish();
    using IGraphicsSubmission submission = device.Queue.Submit([commands]);
    await submission.WaitAsync();
}
```

EffectsのgraphはImageEffectSubgraphです。Sourceは適用対象の入力画像、Graphは親graphの借用参照です。
AppendGaussianBlur等は数値を直接受け取り、EffectImageを返します。内部の固定資源を部分ビューが所有し、
Append2Dの準備ownerが保持します。独立したgraph、再import、Compile、Record、Submitはありません。
独自効果はscope.AppendEffect、新しい便利拡張メソッド、またはscope.Graphへのpass宣言で追加できます。

背景への適用は記録中に次のように指定します。

```csharp
canvas.DrawBackdropEffect(new BackdropEffectOptions2D
{
    OutputBounds = new Rect2D(250, 20, 200, 100),
    Effects = graph =>
    {
        var source = graph.Source;
        var blurred = graph.AppendGaussianBlur(source, 3, 3);
        return graph.AppendOpacity(blurred, 0.8f);
    },
});
```

任意のコールバックには必要入力ROIの照会契約がないため、背景は現在描画先の有限領域全体を取得します。
効果の出力は最後にclipされ、元背景との置換はeffect*c + original*(1-c)です。
Append失敗時は親graphを捨てて再構築します。GPU完了後にcommand、compiled plan、準備ownerの順で解放します。準備ownerのDisposeに失敗した場合は、成功したentryを再解放せず、失敗したentryだけを次回Disposeで再試行できます。

設計・APIは [GRAPHICS-0022](../../../docs/adr/graphics/GRAPHICS-0022-2d-render-graph-layers.md)、
共通の部分グラフは [GRAPHICS-0017](../../../docs/adr/graphics/GRAPHICS-0017-image-effects.md) を参照してください。

## Resourcesからの生成

`Lumyte.Resources.Graphics.Drawing2D.RenderGraph`を参照すると、純粋な2Dと同じ生成用リソースを使えます。

```csharp
using var resource = await manager.AcquireRenderer2DAsync();
using var renderer = resource.CreateRenderGraphRenderer(
    commandRenderers, layeredList, target, bindings);
using var prepared = await parent.Append2D(renderer);
```

起動時の`UseGraphicsShaders<Renderer2DResource>(vertex, fragment)`で描画用のシェーダを設定します。
Effectも同じAPIの`UseGraphicsShaders<ImageEffectShaderResource>(vertex, fragment)`で指定します。
親graphには`AddImageEffects(manager)`で接続します。省略時はそれぞれ埋め込み版を使います。

生成したレンダラーは一世代を固定し、preparedはGPU使用終了まで独立して保持します。
HotReloadやdevice復旧後は、同じReferenceからレンダラーを生成し直します。
入力画像とEffectsもpublicationを揃える場合だけ、生成のsnapshot引数と
`parent.ImportResources().UseSnapshot(snapshot)`へ同じSnapshotを渡します。
compiled planの記録前にもprogramの失効を検査します。

手動構成ではconstructorへDrawingResources2Dを渡します。GPU資源は利用側が保持するか、
resourceOwnerへ所有者を渡してrendererとpreparedの内部共有に移譲します。
fragment artifactはpipelineのshaderから取得し、別のprogram取得経路は持ちません。
