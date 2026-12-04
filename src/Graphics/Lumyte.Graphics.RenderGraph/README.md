# Lumyte.Graphics.RenderGraph

RenderGraphはdevice-freeの専用宣言adapterです。AddPass/Create/Import/Use/DependsOnはこの名前空間の宣言だけに属し、共通pipeline作者や実行builderの公開APIにはありません。

`Compile(inputStage)`は明示的な`GraphicsInputStage<TFrame,TInput>`を受け、通常の`GraphicsPipelineTemplate<TFrame,RenderGraphOutput>`を返します。入力stageも独立したContractを持ち、全入力symbolとnative取得fieldを一対一に対応させます。`TextureField`/`BufferField`/`ShaderDataField`で対応する論理fieldを構築し、input ContractのOriginsとInputProjectionを宣言してください。

```csharp
using GraphicsPipelineTemplate<Frame, RenderGraphOutput> template =
    author.Compile(inputStage);
using var builder = new GraphicsPipelineBuilder(device);
builder.Invoke(template, frame);
using CompiledGraphicsPipeline plan = builder.Compile();
// RecordAsync / Finish / Submit / Wait / 完了後のDispose。
```

完全な画像・buffer入力とcopyの例は`samples/Lumyte.Graphics.Shared/RenderGraphExercise.cs`にあります。引数map、binding map、未Compileの作者を実行builderへ渡す入口はありません。input native allocationを再利用templateのclosureへcaptureしないでください。

adapterは全資源・pass・use・依存とfield対応をコピーした内部immutable宣言を、共通側の検査付きlowering境界へ一括で渡します。callback時に作者を再生したりtopologyを追加したりしません。各挿入は通常の共通stage契約、準備・参照・記録、culling、barrier、所有権の検査を通ります。

`RenderGraphRecordingContext`は宣言されたGetTexture/GetBuffer/GetShaderDataBuffer、正確な宣言済みCreateTextureViewと同期Commandsを提供します。attachment viewも`UseTexture(texture,view,state,scope)`へ静的に宣言します。ビューは計画からの借用で、callback外ではcontextを使用できません。ビュー予算は全挿入で4096、準備/native確保前に検査します。

既存engineの入力取り込みは`RenderGraphInputImports`の型付きinputstage便利入口を利用できます。これらもCompile(inputStage)と通常Invokeを通り、GPU確保や命令記録を挿入時には行いません。最終出力をrootにしない挿入には`GraphicsOutputSelection.None`を明示し、外部write/Observableだけを保持します。

[共通作者API](../Lumyte.Graphics.Pipelines/README.md)と[GRAPHICS-0074](../../../docs/adr/graphics/GRAPHICS-0074-contract-based-graphics-pipelines.md)を参照してください。
