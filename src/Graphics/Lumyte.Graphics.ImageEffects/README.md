# Lumyte.Graphics.ImageEffects

2Dと3Dで共有するlinear premultiplied RGBA画像処理を、Graphics専用テンプレートとして宣言します。
RenderGraphの参照は不要で、共通Graphics.Pipelinesだけで計画・準備・記録できます。
ColorMatrix・GaussianBlur・Opacity・Composite・PostProcessと独自effectは同じ作者契約です。

## 便利入口と明示的な再利用

```csharp
EffectImage blurred = builder.AppendGaussianBlur(source, 3, 3);
EffectImage faded = builder.AppendOpacity(blurred, 0.5f);
```

これらのAppendも内部ではspecialization→GraphicsPipelineTemplate→通常Invokeを通ります。
毎回のspecializationを省きたいときは、画像仕様を明示して再利用します。

```csharp
ImageEffectPipeline effects = ImageEffectGraph.Create(
    new GaussianBlurEffect(3, 3), ImageEffectGraph.Source()).Compile();
using ImageEffectGraphicsTemplate specialized = effects.Specialize(
    [new(source.Bounds, source.ColorSemantic, source.Texture.Description)]);
EffectImage output = specialized.Invoke(builder, [source]);
```

ImageEffectGraph.Compileは粗い演算トポロジーの解析です。
Specializeがdevice-freeの画像仕様からGPU資源・pass/use・state/scope・prepare/record recipeを確定します。
specialized.Templateは共通GraphicsPipelineTemplateで、Invokeは通常の共通builder.Invokeへ接続します。
neutral Core templateは作者の依存解析だけに使い、それだけをGPU定義として実行しません。

同じbounds/semantic/descriptorの別input handleには同じspecialized templateを再利用できます。
origin・寸法・semanticが変わる場合は再specializeしてください。暗黙のspecialization cacheはありません。
別frameのnative allocationやshader providerを再利用定義へ保存することはありません。

## 複数入力・generator・画像契約

```csharp
ImageEffectPipeline composite = ImageEffectPipeline.Create(
    new CompositeEffect(EffectCompositeMode.SrcOver));
EffectImage combined = builder.AppendEffectPipeline(composite, foreground, background);
```

InputCountは独立した入力数です。順序付きで直接束縛し、packing用GPU passは追加しません。
Graph由来の定義は従来どおり一つのsourceを全Source葉で共有します。
0入力generatorはCreateで構築でき、標準入口はDisplayLinear、明示contextではそのsemanticを使います。
Graph由来generatorはsourceのsemanticを引き継ぎます。

EffectImageはgraph-localな単一mip/layerのRgba16Float、linear premultiplied画像です。
Boundsに整数原点と正の寸法を保持し、宣言された出力領域とtexture descriptorも一致させます。
shared nodeは一回のspecializationで一度だけ宣言し、各InvokeのGPU状態は独立します。
入力の所属・画像仕様・色解釈の不一致は挿入前に拒否し、出力を偽のboundsで公開しません。
深さ256、粗いトポロジー4096stage、262144入力参照の上限を維持します。
GPU template側にも有限のresource/pass/use/dependency上限があります。

scene-linearとdisplay-linearのsemanticは別です。tone mappingは明示変換であり、
単なるgammaやalpha解釈の変更ではありません。HDR・負値・blur領域・大きい整数原点の既存数値契約は維持します。
GetRequiredSourceBoundsはGPUを使わないCPU上の逆領域照会です。

## 独自effect作者

ImageEffectDefinitionのGetOutputBounds/GetRequiredInputBoundsとDeclarePassesを実装します。
DeclarePassesはEffectTemplateContext、GraphicsPipelineTemplateBuilder、EffectTemplateImageを受け取り、
`EffectTemplateImage.Value`/`Field`による型付き論理出力と固定GPU recipeを返します。
新規画像は`context.AllocateImage(builder, description, bounds, semantic)`でallocation契約stageとして宣言し、`GraphicsStageContract`を持つ共通Stage/StageAsyncへ接続します。
標準effectもCPU資源準備・固定参照packing・同期記録の別stageとして同じneutral runへ展開します。旧native AppendPassesのfallbackはありません。
Prepare/Record中に作者callbackを呼び直してtopologyを追加することはしません。

EffectTemplateContext.Prepare(builder, initialize)で必要なnative準備をrecipeとして宣言できます。
このinitializeは作者時点には実行されず、live stageのPrepareで新しいEffectPreparationContextを受け取ります。
生成した部分資源は直ちにcontext.Ownへ移し、その後で失敗しても回収できるようにします。
未準備の借用資源を、作者宣言が失敗しただけでDisposeする契約にはしません。

native shader/pipelineを作者のclosureへ隠さず、ImageEffectShadersをInvokeへ渡してください。
shader providerは明示的な入力stageのCPUサービスfieldとなり、native資源生成はlive Prepareまで遅延します。
既存shaderを渡す場合は借用で、最後のGPU利用と回収が終わるまで所有者を保持します。
Resources連携も共通extension configurationから各Invokeへproviderを渡します。

## 所有・終了・失敗

共通builderが資源identity・hazard・culling・barrier・allocation・binding・Record・lifetimeを管理します。
Record後のFinish/Queue.Submit/Waitは呼出側が行い、AppendやspecializationをGPU完了とみなしません。
不要なGPU passとそのprepared payloadはcullします。明示的なKeepAlive準備の副作用は残ります。

template.Disposeは新規Invokeを閉じ、挿入済みconsumerの定義は保持されます。
開始した準備やGPU利用は実終端まで保持し、view/allocationの後にlifetimeを解放します。
回収失敗は同じownerからretryし、部分計画や資源を失いません。partial Invoke失敗でsealedになったbuilderはdiscardします。
ImageEffectSubgraphは共通builderの借用ビューで、Disposeは追記を閉じるだけです。
同一builderの並行変更や、任意の作者captureのdeep clone・自動Disposeは保証しません。

設計と移行差分は [GRAPHICS-0072](../../../docs/adr/graphics/GRAPHICS-0072-image-effect-pipelines.md) を参照してください。
