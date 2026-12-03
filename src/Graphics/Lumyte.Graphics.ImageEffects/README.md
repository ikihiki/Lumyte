# Lumyte.Graphics.ImageEffects

2Dと3Dで共有するlinear premultiplied RGBA画像処理を、共通パイプラインで解析・配送してGraphics共通基盤へ宣言します。
すべての効果はImageEffectDefinitionを継承し、パラメーター・領域計算・固定のAppendPassesを持ちます。
提供するColorMatrix・GaussianBlur・Opacity・Composite・PostProcessも同じ契約を使います。

```csharp
EffectImage blurred = graph.AppendGaussianBlur(source, 3, 3);
EffectImage faded = graph.AppendOpacity(blurred, 0.5f);
```

共通builderのAppend拡張メソッドは入力画像と数値・行列などのパラメーターを受け取り、パスだけを追加します。
効果やDAGを返しません。利用者が効果をnewする必要はありません。レンダラーの差し替え・DI登録はなく、処理方式を変えるときは新しい効果型を追加します。
利用者はImageEffectDefinitionの領域計算とAppendPassesを実装し、独自のAppend拡張メソッドから
graph.AppendEffect(effect, inputs)を呼べます。

再利用するDAGや2Dへの適用には、別途明示的に効果とgraphを組み立てます。

```csharp
var blur = new GaussianBlurEffect(3, 3);
var effect = ImageEffectGraph.Create(blur, ImageEffectGraph.Source());
ImageEffectPipeline pipeline = effect.Compile(); // GPU資源を持たない再利用定義
EffectImage output = graph.AppendEffectPipeline(pipeline, source);
```

入力は単一mip/layerのRgba16Floatで、原点と範囲をEffectImage.Boundsに保持します。
入力数・領域・色semanticを検証し、共有nodeは一度だけ展開します。0入力の画像生成も可能です。
DAG経路ではSourceのsemanticを、直接AppendEffectの0入力生成ではDisplayLinearを使います。

効果は複数のrender／compute／copy passを追加できます。spanをcallbackに保存せず、
必要な値をコピーし、固定GPU資源はcontext.Ownへ移してください。
標準のAppendは画像だけを返し、準備開始前から共通builderが固定資源を所有します。
呼び出し側はgraph.Compile・Record・Submitと完了待機を行い、GPU完了後にcompiled planを解放します。
Compile前の放棄やAppend失敗ではgraphをDisposeし、解放に失敗した場合は同じ所有者から再試行します。
成功したCompileでgraphの構築は閉じるため、次のフレームは新しいgraphへ追加します。

設計と公開APIは [GRAPHICS-0072](../../../docs/adr/graphics/GRAPHICS-0072-image-effect-pipelines.md) を参照してください。

画像処理はGraphicsPipelineBuilder.Deviceの借用deviceを使い、CreateTexture・AddPass・UseTextureで宣言します。
画像資源・GPU依存順・barrier・一時allocationはGraphics共通基盤が管理します。画像演算の依存は共通PipelineTemplateに解析し、Appendごとに新しいCompiledPipelinePlanと型付きEnvironmentで配送します。別のGPU schedulerは作りません。
ImageEffectGraph.GetRequiredSourceBounds(output)は遅延設定のCPU上の領域照会として使えます。

ImageEffectSubgraphは親graphとSource画像を持つ部分ビューです。レイヤー等のコールバックで
scope.AppendGaussianBlur(scope.Source, 3, 3)を呼ぶとEffectImageを返し、親graphの拡張状態と所有権を共有します。
独立したgraphやplanは生成せず、すべての処理を親graphへ追加します。scope.Disposeはビューを閉じるだけで、固定GPU資源を解放しません。

## Graphの拡張としての利用

`graph.AppendEffects(effectGraph, source)`はgraph内で一つの`ImageEffectsPipelineContext`を取得してパスを追加します。
2Dのコールバックや他の拡張からも同じメソッドを呼べます。拡張未登録でも既定の埋め込みシェーダで動き、
ResourceManagerは不要です。複数拡張を明示的に構成するときは、初期化時に次のように登録できます。

```csharp
using var extensions = await new GraphicsPipelineExtensionsBuilder()
    .AddImageEffects()
    .Add(static graph => new AppLayerImports(graph))
    .BuildAsync();

using var graph = new GraphicsPipelineBuilder(device, extensions: extensions);
EffectImage output = graph.AppendEffects(effectGraph, source);
graph.MarkOutput(output.Texture);
using var plan = graph.Compile();
// Record・Submitし、GPU完了後にplanをDisposeする。
```

`AppLayerImports`は利用者が作る拡張型の例です。シェーダをAppendへ渡す必要はなく、
BuildAsyncが返す構成は変更せずフレーム間で再利用し、factoryの生成結果はGraphごとに共有します。各Appendの準備ContextはGraphへ登録し、
すべての拡張の所有権をCompile時に同じPlanへ移します。

## 外部からロードしたシェーダ

`builder.AddImageEffects(shaders)`へ、取得済みの`ImageEffectShaders`を渡せます。二つのartifactはfullscreen vertexとeffect fragmentの既存shader ABIを満たす必要があります。省略した既定構成はDLL埋め込み版を使い、共通artifactは初回だけロードします。

直接ロードでもResourceManagerからの取得でも同じ型を使います。ResourceManagerとの接続には、任意の[Lumyte.Resources.Graphics.ImageEffects](../Lumyte.Resources.Graphics.ImageEffects/README.md)が既定シェーダの取得とEffectの所有をまとめます。本パッケージ単独の利用にResourcesは不要です。

直接渡したシェーダは借用です。外部のLeaseやmodule所有者を固定GPU資源より長く保持してください。独自の連携factoryでは、Leaseの寿命を先にgraph.Retainへ登録してからImageEffectsPipelineContextを返すと、逆順解放で固定GPU資源を先に返せます。ResourceManagerとの接続パッケージはこの順序を引き受けます。

低水準の`AppendEffectsWithContext`または`AppendEffectWithContext`を使う場合は、呼び出す前にEffectPreparationContextをgraph.Retainへ渡すか、明示的な所有者で保持します。構築途中で失敗してもcontextにcleanupが残るため、解放自体の失敗も再試行できます。失敗したcontextでの追加や記録は拒否します。

`ImageEffectShaders`には`IGraphicsShader`を二つ渡すconstructorもあります。同じdevice上の既存moduleを借用し、各passでのmodule再生成を避けます。Effectの準備Contextは借用moduleをDisposeしません。直接所有する側、またはResourceManagerのLeaseが、GPU完了と固定GPU資源の解放まで保持します。

## HDR の色調整と tone mapping

`graph.AppendPostProcess(source, exposure: 1, saturation: 0.8f, vignette: 0.2f, toneMap: true)` は
露出・彩度・ビネットを処理します。縦横比は画像の範囲から求め、alpha を保ったまま straight RGB を処理して
premultiply し直します。alpha zero の RGB は zero です。DAG には `PostProcessEffect` を使用します。

`toneMap: true` の Reinhard mapping は SceneLinear 入力を要求し、DisplayLinear 出力へ変換します。
false なら入力 semantic を保持します。各効果は `GetOutputColorSemantic` で変換を宣言し、既定は入力を保持します。
合成の各入力は同じ semantic が必要です。単一 effect、DAG、subgraph で同じ規則を使います。
Resources で共有する場合も既存の `AddImageEffects(manager)` を使用します。
カスタム effect fragment は追加された operation 6 の処理にも対応してください。

DAG 内の各ノードには、その入力 semantic に合う EffectPreparationContext のビューを渡します。
tone mapping 後の独自効果でも AppendEffectWithContext への委譲が可能です。
ビューは固定資源の所有者と失敗状態を共有し、Graph／Plan がまとめて一度だけ解放します。

## 解析済みパイプラインの再利用

`ImageEffectGraph.Compile()`は固定トポロジーを一度解析し、同じCPU定義を返します。
既存の`graph.AppendEffects(effectGraph, source)`も内部で同じ解析済み定義を使います。
各回の入力・結果slot・実行plan・準備資源は別なので、別frameの画像や出力を再利用しません。
同一graphへの並行appendは対象外です。独自effectのcaptureも、作者が不変性・並行利用を保証してください。

複数の独立した画像を一つのeffectへ直接渡す場合は、次のようにします。

```csharp
ImageEffectPipeline composite = ImageEffectPipeline.Create(
    new CompositeEffect(EffectCompositeMode.SrcOver));
EffectImage combined = graph.AppendEffectPipeline(composite, foreground, background);
```

`InputCount`は必要な入力数、`StageCount`はsourceと演算の数です。入力をまとめる余分なGPU passはありません。
0入力generatorもCreateで解析でき、標準入口ではDisplayLinear、外部context入口ではそのcontextのsemanticを使います。
Graph由来の定義は従来どおり一つのsource画像を受け取り、generatorだけの場合もsourceのsemanticを引き継ぎます。

CompileではeffectのAppendPassesを呼ばず、GPU画像やshaderを準備しません。
AppendはCPU上のpass宣言までで、CommandBufferの送信・GPU完了待機ではありません。
固定の上限は4096stage、深さ256、262144入力参照です。
入力と出力は同じgraphに所属する正の領域の画像で、宣言したbounds/semanticに一致しなければ拒否します。
失敗したgraphはdiscardし、graphまたは事前所有したcontextをDisposeしてください。
資源解放が失敗した場合の同じownerからのretryは従来どおりです。

## RenderGraph非依存

ImageEffectsのproject/assembly参照と公開handle/context型はGraphics.Pipelines以下だけを使います。
EffectImage.TextureはGraphicsPipelineTexture、独自effectのAppendPassesの受け口はGraphicsPipelineBuilderです。
ImageEffectsPipelineContextとImageEffectPipelineExtensionsが上位RenderGraphなしで利用できます。
RenderGraphから呼ぶ場合も同じ共通builder identityを使い、native画像の再importやopaqueな別graph記録を挟みません。
