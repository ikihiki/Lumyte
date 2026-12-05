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

内部でも専用の入力stage契約、immutable adapter snapshot、通常のtyped Invokeと同じ単一engineを通り、第二のgraph engineや命令型pipelineへの迂回路は作りません。型付きbufferとshaderdataのGet/Export/GetFinalScopeにも対応します。MarkOutputはtexture/buffer/shaderdataの結果保持だけを宣言し、最終状態やHostReadを追加しません。CPU読取りなどの最終用途はExportBuffer/ExportShaderDataBufferへ明示し、そのscopeとmemoryの検査を受けます。

## 明示的なpipeline部品としての利用

通常と同じ`RenderGraph(device)`へ具体的なnative資源と初期状態をImportし、Create/AddPass/Use/出力を宣言します。`CompileToTemplate()`は呼出側の入力stage、frame、入力の再指定なしで、共通`GraphicsBoundPipelineTemplate`を返します。

```csharp
using GraphicsBoundPipelineTemplate template = graph.CompileToTemplate();
using var execution = new GraphicsPipelineBuilder(device);
GraphicsPipelineTemplateInstance instance = execution.Invoke(template);
// instance.Texture(texture) / Buffer(buffer) / ShaderDataBuffer(shaderData) を後続部品へ渡す。
// ImageEffects参照がある場合、同じexecutionへそのまま合成できます。
// EffectImage effected = execution.AppendOpacity(new(instance.Texture(color),
//     new(0, 0, width, height), EffectColorSemantic.SceneLinear), 0.5f);
using CompiledGraphicsPipeline plan = execution.Compile();
// Record / Finish / Submit / Wait は呼出側が行う。
```

これはdevice-freeの再利用レシピではなく、具体的な借用importと明示した初期状態を保持するbound定義です。資源所有権は移転せず、呼出側がGPU退役まで資源を生存させます。同じdeviceへの一度のInvokeだけを許し、失敗したadmissionも消費します。再実行は現在の初期状態で新しいgraphを宣言してください。別deviceや不正な出力選択など消費前の検査失敗はadmissionを消費しません。

共通typed pipelineのstage-local Contract/InputStage/typed frame APIは変更しません。RenderGraphの内部acquisitionは、その同じ検査付きimmutable loweringと通常typed Invokeを通ります。公開symbolic入力slotやbinding map、第二のengineはありません。

[共通作者API](../Lumyte.Graphics.Pipelines/README.md)を参照してください。
