# Lumyte.Graphics.RenderGraph

RenderGraphはdevice-freeのテンプレート作者adapterです。runtime builderは継承せず、
`Compile()`は [Graphics.Pipelines](../Lumyte.Graphics.Pipelines/README.md) の
`GraphicsPipelineTemplate`を返します。GPU資源・pass・use・state/scope・依存・準備recipeを
テンプレートとして保持し、実行時の画像・prepared ownerは保存しません。

```csharp
var author = new RenderGraph();
GraphicsTemplateTexture input = author.InputTexture(inputDescription);
GraphicsTemplateTexture result = author.CreateTexture(outputDescription);
// author.AddPass(...).UseTexture(...)でsymbolに対するrecord recipeと依存を宣言する。
author.MarkOutput(result);
using GraphicsPipelineTemplate template = author.Compile();

using var builder = new GraphicsPipelineBuilder(device);
GraphicsPipelineTemplateInstance call = builder.Invoke(template,
    new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> { [input] = liveInput });
builder.MarkOutput(call.Texture(result));
using CompiledGraphicsPipeline plan = builder.Compile();
// Record / Finish / Submit / Wait / 完了後のDispose。
```

この抜粋ではwriterのrecord recipeを省略しています。未初期化の結果は実際のCompileで拒否します。
作成済みtemplateは通常のInvokeへ渡します。`builder.AddRenderGraph(rawAuthor, inputs, arguments)`は
未CompileのRenderGraphだけを受け、内部でCompile→Invoke→一時template閉鎖を行う省略記法です。
この拡張は上位assemblyに置き、共通側からRenderGraphへ依存しません。

専用GraphicsPipelineTemplateBuilderでも同じGPU定義を直接作れます。
InputBuffer/CreateBuffer/ShaderDataBufferとtyped parameter、range/accessの宣言にも対応します。
入力native allocationはテンプレートにcaptureせず、Invokeへ明示bindingします。
MarkOutputは戻り値projectionであり、挿入した全passを強制的に生存させません。
最終出力はcallerがMarkOutputし、Exportは観測可能な外部最終state/scopeとして区別します。

旧RenderGraph(device).Compileの一回記録用APIは残しません。
raw imperativeなconsumerはGraphicsPipelineBuilderを直接使い、
旧RenderGraphTexture/Context等は共通GraphicsPipeline型へ移行してください。
同じ一つのcompilerがInvoke後の全体のculling/barrier/allocation/preparation/record/lifetimeを管理します。
詳細は [GRAPHICS-0072](../../../docs/adr/graphics/GRAPHICS-0072-image-effect-pipelines.md) を参照してください。
