# Lumyte.Graphics.RenderGraph

RenderGraphは [Graphics.Pipelines](../Lumyte.Graphics.Pipelines/README.md) の上位入口です。
資源・pass・barrier・allocation・preparation・shader binding・記録・寿命の実装は共通基盤に移しています。
RenderGraph自身には二つ目のcompilerやGPU資源台帳を持たせません。

```csharp
using Lumyte.Graphics.RenderGraph;
using Lumyte.Graphics.Pipelines;

using var graph = new RenderGraph(device, "frame");
GraphicsPipelineTexture color = graph.CreateTexture(description);
// AddPass / UseTexture / MarkOutput等は共通builderの操作。
using CompiledGraphicsPipeline plan = graph.Compile();
// Record / Finish / Submit / Wait / 完了後のDisposeは共通管理の契約に従う。
```

RenderGraphはGraphicsPipelineBuilderを継承し、同じ資源identityとcompilationを使います。
ImageEffectsだけを使う利用者はRenderGraphではなくGraphicsPipelineBuilderを直接作れます。
旧RenderGraphTexture・RenderGraphContext・CompiledRenderGraph等の専用名は共通のGraphicsPipeline型へ移行します。
constructor入口は残りますが、旧handle/context/observer型の互換shimを提供するものではありません。
既存の採用ADR本文は履歴として維持し、今回の移設はGRAPHICS-0072に記録します。
