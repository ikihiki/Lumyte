# Lumyte.Graphics.RenderGraph

## 単独のRenderGraph

`RenderGraph(device)`は、共通pipelineのInputStage/Contract/Builder/Invokeを利用者へ要求しない一回記録用の作者です。公開ハンドル、pass、context、compiled facadeもこの名前空間に属します。

```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.RenderGraph;

using var graph = new RenderGraph(device);
RenderGraphTexture source = graph.ImportTexture(nativeSource, TextureState.CopySource,
    new(PipelineStage.Copy, ResourceAccess.CopyRead));
RenderGraphTexture output = graph.CreateTexture(outputDescription);
graph.AddPass("copy", context => context.Commands.CopyTexture(
    new() { Texture = context.GetTexture(source), Width = nativeSource.Width, Height = nativeSource.Height },
    new() { Texture = context.GetTexture(output), Width = nativeSource.Width, Height = nativeSource.Height }))
    .UseTexture(source, TextureState.CopySource, new(PipelineStage.Copy, ResourceAccess.CopyRead))
    .UseTexture(output, TextureState.CopyDestination, new(PipelineStage.Copy, ResourceAccess.CopyWrite), discard: true);
graph.MarkOutput(output);
using CompiledRenderGraph plan = graph.Compile();
// await plan.RecordAsync(commands); commands.Finish(); Queue.Submit / Wait は呼出側が行う。
```

取込み元は借用です。Compileで作者を閉じても、生成済み計画の寿命は独立します。未使用pass/allocationの除去、同期、静的ビュー予算4096、callbackの所属と終了、GPU退役までの保持、解放失敗のretryは共通engineと同じ検査を使います。ビューは正確なrecipeをUseTexture/UseTextureViewへ宣言し、計画から借用します。

内部でも専用の入力stage契約、immutable adapter snapshot、通常のtyped Invokeと同じ単一engineを通り、第二のgraph engineや命令型pipelineへの迂回路は作りません。型付きbufferとshaderdataのGet/Export/GetFinalScopeにも対応します。

## 明示的なpipeline部品としての利用

`RenderGraph()`はdevice-freeの宣言作者です。単独実行と同じ名前空間のhandle/pass/contextを使います。AddPass/Create/Import/Use/DependsOnはこの名前空間の宣言だけに属し、共通pipeline作者や実行builderの公開APIにはありません。

`CompileToTemplate(inputStage)`は明示的な`GraphicsInputStage<TFrame,TInput>`を受け、通常の`GraphicsPipelineTemplate<TFrame,RenderGraphOutput>`を返します。入力stageも独立したContractを持ち、全入力symbolとnative取得fieldを一対一に対応させます。`TextureField`/`BufferField`/`ShaderDataField`で対応する論理fieldを構築し、input ContractのOriginsとInputProjectionを宣言してください。

device-free作者の`InputTexture`/`InputBuffer`/`InputShaderDataBuffer`はsymbolic入力です。device付き作者のnative ImportやCompileToTemplateとの混用は、作者を変更する前に拒否します。再利用templateへnative frame/resourceはcaptureしません。

```csharp
using var author = new RenderGraph();
// symbolic入力、field対応、pass、出力を宣言。
using GraphicsPipelineTemplate<Frame, RenderGraphOutput> template =
    author.CompileToTemplate(inputStage);
using var builder = new GraphicsPipelineBuilder(device);
GraphicsPipelineTemplateInstance instance = builder.Invoke(template, frame);
// instance.Texture(texture) / Buffer(buffer) / ShaderDataBuffer(shaderData) で共通handleへ射影。
using CompiledGraphicsPipeline plan = builder.Compile();
// RecordAsync / Finish / Submit / Wait / 完了後のDispose。
```

完全な画像・buffer入力とcopyの例は`samples/Lumyte.Graphics.Shared/RenderGraphExercise.cs`にあります。引数map、binding map、未Compileの作者を実行builderへ渡す入口はありません。input native allocationを再利用templateのclosureへcaptureしないでください。

adapterは全資源・pass・use・依存とfield対応をコピーした内部immutable宣言を、共通側の検査付きlowering境界へ一括で渡します。callback時に作者を再生したりtopologyを追加したりしません。各挿入は通常の共通stage契約、準備・参照・記録、culling、barrier、所有権の検査を通ります。

`StandaloneRenderGraphContext`は宣言されたGetTexture/GetBuffer/GetShaderDataBuffer、正確な宣言済みCreateTextureViewと同期Commandsを提供します。attachment viewも`UseTexture(texture,view,state,scope)`へ静的に宣言します。ビューは計画からの借用で、callback外ではcontextを使用できません。ビュー予算は全挿入で4096、準備/native確保前に検査します。

既存engineの入力取り込みは`RenderGraphInputImports`の型付きinputstage便利入口を利用できます。これらも内部の検査付きloweringと通常Invokeを通り、GPU確保や命令記録を挿入時には行いません。最終出力をrootにしない挿入には`GraphicsOutputSelection.None`を明示し、外部write/Observableだけを保持します。

[共通作者API](../Lumyte.Graphics.Pipelines/README.md)と[GRAPHICS-0074](../../../docs/adr/graphics/GRAPHICS-0074-contract-based-graphics-pipelines.md)を参照してください。
