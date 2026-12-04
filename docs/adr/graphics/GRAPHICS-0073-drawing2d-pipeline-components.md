# ADR-GRAPHICS-0073: 2Dの準備と描画を型付きパイプラインへ統合する

- 状態: 採用
- 日付: 2026-12-04
- 基準コミット: `ebbae542bdffd077b2844b00e21f8e636595ce6f`
- 変更関係: 一部変更
- 変更元: [GRAPHICS-0022の準備と実行](GRAPHICS-0022-2d-render-graph-layers.md#記録準備実行の三段階)
- 変更対象: 組込み2D描画の準備、親グラフへの展開、実行ごとの資源保持
- 継続する判断: レイヤーと背景効果の合成規則、直接描画と既存拡張の接続

## 背景

2D描画の利用者は非同期で準備した資源を、描画とGPUの使用終了まで保持する。基準時点では準備と描画の呼び出しが分かれ、部品ごとの準備を同じ実行へ組み込みにくい。準備済み資源を再利用する定義に保存すると、別のフレームへ持ち越してしまう。

比較元は基準コミットの以下の実装である。

- `src/Graphics/Lumyte.Graphics.Drawing2D.RenderGraph/RenderGraphRenderer2D.cs`の`AppendAsync`は準備後に親グラフへ描画を追加する。
- `src/Graphics/Lumyte.Graphics.Pipelines/GraphicsPipelineTemplateBuilder.cs`は資源と処理の依存を再利用する定義へ保存する。

[GRAPHICS-0072の決定](GRAPHICS-0072-image-effect-pipelines.md#決定)に従い、資源管理と画像効果の宣言には共通のGraphicsテンプレートを使う。

## 決定

DrawListからGraphicsテンプレート（`GraphicsPipelineTemplate`）を直接作り、準備と描画を同じ実行のサブパイプラインへ分ける。部品作者は型付きの処理を接続でき、利用者が解析用の中間オブジェクトを管理する必要はない。実行ごとの資源は再利用する定義から分離する。

### 利用者の変更前・変更後

変更前は`Append2D`で非同期準備を終えてから描画を記録する。以下は基準時点のAPIで、レンダラーと親グラフの生成を省略している。

```csharp
using PreparedDrawingPasses2D prepared = await parent.Append2D(renderer);
using CompiledGraphicsPipeline plan = parent.Compile();
plan.Record(commands);
// 呼び出し側がFinish、Submit、GPU完了待ちを行う。
// commands、plan、preparedの順に解放する。
```

変更後は今回追加する`Compile`へ元の記録を渡す。以下は入力画像を使わない正常終了例で、デバイス、描画リスト、描画先の記述子、キャンセル要求の生成を省略している。

```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;

using var drawing = DrawingPipelineTemplate2D.Compile(list,
    new DrawingTargetInfo2D
    {
        Description = description,
        LoadOp = AttachmentLoadOp.Clear,
    }, device.Caps);
using var resources = new DrawingPipelineResources2D(device);
using var parent = new GraphicsPipelineBuilder(device);
var target = parent.CreateTexture(description);
parent.Invoke(drawing.Template,
    new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture>
    {
        [drawing.Target] = target,
    },
    new GraphicsTemplateArguments().Set(drawing.Resources, resources));
parent.MarkOutput(target);
using CompiledGraphicsPipeline plan = parent.Compile();
using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
await plan.RecordAsync(commands, cancellationToken);
commands.Finish();
using IGraphicsSubmission submission = device.Queue.Submit([commands]);
await submission.WaitAsync();
// この正常終了例では、ここから上記のusingを逆順に解放できる。
```

`RecordAsync`が非同期準備から同期記録までを行う。GPUへの送信と完了待ちは呼び出し側に残る。失敗時の解放順序は「キャンセルと資源の解放」で定める。

### 定義と実行ごとの入力を分ける

テンプレートは描画内容、描画先の形状、資源の種類と寸法を固定する。`Compile`は必要な配列をコピーし、元のDrawListや画像のビューを保存しない。内容や資源の構造を変える場合は再コンパイルする。

画像はコンパイル中の`inputDiscovered`で順序を確認し、実行時に同じ順序で渡す。以下は画像の登録と使用時の状態遷移を省略した例である。

```csharp
var sourceViews = new List<IGraphicsTextureView>();
using var drawing = DrawingPipelineTemplate2D.Compile(list, targetInfo,
    device.Caps, inputDiscovered: (_, view) => sourceViews.Add(view));
// sourceViewsは呼び出し側の対応表であり、テンプレートには保存されない。
// frameImagesは今回の親グラフに登録した画像で、必要な間は呼び出し側が保持する。
for (int i = 0; i < drawing.Textures.Count; i++)
{
    bindings.Add(drawing.Textures[i], frameImages[i]);
}
parent.Invoke(drawing.Template, bindings,
    new GraphicsTemplateArguments().Set(drawing.Resources, resources));
```

描画先と画像の記述子は定義のものと一致させる。別の親グラフのハンドルや不足した引数は挿入時に拒否する。同じ定義を再利用しても、実行状態や一時資源は共有しない。

### 準備部品を型付きで接続する

部品作者は`GraphicsPreparationPipelineBuilder<TInput>`で準備を記述する。`Stage`は同期処理、`StageAsync`は非同期処理を表し、定義順に実行する。`SubPipeline`は子定義を接続し、実行ごとに子の状態を作る。

以下は数値の準備部品を合成し、同期記録へ結果を渡す例である。描画命令と資源の読み書き宣言は省略している。

```csharp
var child = new GraphicsPreparationPipelineBuilder<int>();
var shifted = child.Stage("offset", child.Input, (_, value) => value + 1);
var author = new GraphicsPreparationPipelineBuilder<int>();
var nested = author.SubPipeline("prepare-child", author.Input,
    child.Compile(shifted));
var ready = author.StageAsync("prepare-async", nested,
    async (_, value, token) =>
    {
        await Task.Yield();
        token.ThrowIfCancellationRequested();
        return value * 2;
    });
var payload = author.Stage("payload", ready,
    (_, value) => new PreparedComponent(value));
var graphics = new GraphicsPipelineTemplateBuilder();
var input = graphics.Parameter<int>();
graphics.AddPass("draw-component", author.Compile(payload), input,
    (context, value) =>
    {
        // 宣言した資源をcontextで解決し、value.Valueを使って同期記録する。
    }).KeepAlive();
using var template = graphics.Compile();
parent.Invoke(template, arguments: new GraphicsTemplateArguments().Set(input, 3));
// RecordAsyncが準備を実行すると、同期記録にはValueが8の結果が渡る。

sealed record PreparedComponent(int Value) : IDisposable
{
    public void Dispose() { }
}
```

最終結果は`class, IDisposable`という型制約で資源の解放に対応させる。中間の値には値型も使える。既定値や他の定義の値を接続すると、構築時に拒否する。

途中のStageやStageAsyncがIDisposableを返した場合も、実行の所有者は直ちに保持する。後続部品が失敗しても、この結果は解放対象に残る。以下は接続と実行を省略した部品の定義例である。

```csharp
var parts = new GraphicsPreparationPipelineBuilder<int>();
var held = parts.Stage("owned", parts.Input,
    (_, value) => new PreparedComponent(value));
var failed = parts.Stage<PreparedComponent, PreparedComponent>("fail", held,
    (_, _) => throw new InvalidOperationException());
var preparation = parts.Compile(failed);
// AddPassへ接続して実行すると失敗するが、heldの資源は保持される。
// commandsの破棄と計画の解放により、その資源も解放する。
```

実際の描画処理には読み書きと同期範囲を宣言する。`KeepAlive`は宣言で表せない副作用を残す指定であり、資源の宣言を代用しない。共有する定義へ2Dを追加する作者は、`DrawingPipelineTemplate2D.Declare`へDrawListと対象の資源を直接渡す。

### 準備を終えてから描画する

コンパイル後の計画は、準備と描画を子境界として持つ。境界は子の開始から完了までをまとめ、準備が成功した場合だけ描画を開始する。

```text
DrawListまたはレイヤーの記録
  → 内部コンパイルで描画配列と資源の構造を固定
  → GraphicsPipelineTemplateへ資源、処理、依存、出力を宣言
  → Invokeで今回の描画先、画像、資源の所有者を指定
  → 親グラフのCompileで不要な処理を除去し、同期を決定
  → CompiledPipelinePlan<RecordingEnvironment>
      ├─ 準備の子境界
      │    資源確保 → 描画用資源の準備 → シェーダー参照の確定
      │    → 型付き準備の子境界 → 非同期で転送データを作成
      └─ 描画の子境界
           転送 → 順序付きの同期描画 → 出力の同期命令
```

`RecordingEnvironment`は実行ごとの情報である。共通の中立計画が依存、終了、開始済み処理の完了待ちを管理し、別のスケジューラーは作らない。子境界はExecutionのCommand投入を意味しない。

同期の`Record`は同期定義に残し、非同期定義では消費前に拒否する。以下の前者は実行時エラーとなり、同じ計画を後者で開始できる。

```csharp
// planは非同期準備を含み、commandsは記録中のものとする。
try
{
    plan.Record(commands);
}
catch (InvalidOperationException)
{
    // この非同期定義は消費前に拒否される。
}

await plan.RecordAsync(commands, cancellationToken);
```

組込み描画は図形、塗り、クリップ、画像、マスクなどの準備部品を持つ。固定のシェーダー参照を確定した後に転送データを作り、その後に描画命令を記録する。完了フックは同期処理に限り、GPUの完了待ちを埋め込まない。

図中の順序は、固定参照を使う組込み準備が選択するものである。部品作者が固定のシェーダー参照を使う場合も、`PrepareAfterShaderReferences`で同じ順序を選ぶ。指定のない通常の準備は参照確定前に実行される。

以下は既に定義した準備部品を接続する例で、部品と入力引数の生成を省略している。

```csharp
graphics.AddPass("pack-references", preparation, input,
    (context, payload) =>
    {
        // 準備で作ったpayloadを使い、同期記録する。
    }).PrepareAfterShaderReferences();
```

この指定により、準備部品は参照確定後に転送データを作れる。任意の未宣言資源を解決できるようになる指定ではない。

### カリングと部分構築の資源を管理する

準備するのは出力から必要と判断した処理だけとする。カリングは不要な処理を除くことであり、その処理のシェーダー生成、転送、一時資源の確保も行わない。

以下は使用しない描画定義を挿入した場合の例である。描画先と画像は親グラフが作る一時資源とし、外部から借用した描画先への書き込みは含めない。

```csharp
parent.Invoke(drawing.Template, bindings, arguments);
// 別の出力も、副作用を残す指定もないものとする。
using var plan = parent.Compile();
await plan.RecordAsync(commands);
// 描画の準備は実行されず、この挿入のための一時資源も確保されない。
```

準備部品が作った部分的な資源は、次の失敗が起きる前に`Own`で渡す。以下の資源は例外が出ても保持され、GPU使用が終わった後の解放対象となる。

```csharp
// Stageのcontextを使う。resourceFactoryと返却型の定義は省略する。
// InitializeAsyncは部品作者が用意する初期化処理とする。
var resource = resourceFactory.Create();
context.Own(resource);
await InitializeAsync(resource, token);
```

準備用のコンテキストは宣言した資源だけを解決し、呼び出し終了後は無効となる。呼び出し側はコンテキストを保存しない。後続部品が失敗しても、移譲済みの資源は解放対象から外れない。

### キャンセルと資源の解放

キャンセル要求は未開始処理を抑止し、開始済み処理の終了まで待つ。例外型だけではキャンセルと判断せず、失敗状態の`OperationCanceledException`は元の失敗として保持する。

以下はキャンセル要求と失敗後の破棄順序を示す。planとcommandsの参照は外側の所有者が保持し、この例ではusingで自動解放しない。解放に失敗した場合の再試行処理は省略している。

```csharp
using var cancellation = new CancellationTokenSource();
try
{
    // 別の操作がcancellation.Cancel()を呼ぶことがある。
    await plan.RecordAsync(commands, cancellation.Token);
}
catch (Exception recordError)
{
    try
    {
        commands.Dispose();
        plan.Dispose();
    }
    catch (Exception cleanupError)
    {
        // 外側の所有者は両参照を保持し、失敗した解放を再試行する。
        throw new AggregateException(recordError, cleanupError);
    }

    throw;
}
```

準備中の計画と挿入済みインスタンスは解放を拒否する。記録の失敗やキャンセルが返った後、呼び出し側は先にcommandsを破棄する。解放が失敗した資源は所有者に残り、次のDisposeで再試行できる。

GPUへの送信後は実完了か、バックエンドが使用終了を確認するまで計画と入力を保持する。以下の送信完了待ちは、記録処理の完了とは別の操作である。

```csharp
commands.Finish();
using IGraphicsSubmission submission = device.Queue.Submit([commands]);
await submission.WaitAsync();
// 実完了後にsubmission、commands、plan、入力の所有者を解放する。
```

待機のキャンセルやデバイス喪失の例外だけでは、GPUが資源を使い終えたとは判断しない。使用終了が未確認なら資源の所有者を残す。失敗時を単純なusingの逆順解放だけで処理しない。

### レイヤーと背景効果を合成する

レイヤーは親のクリップを合成時へ遅らせ、効果の後に全体の不透明度を適用する。背景効果は直前の有限な描画先を取得し、元の背景と効果の結果を被覆率で置換する。塗りとクリップを同じ標本位置で評価し、既存の乗算済みアルファと描画順を保つ。

レイヤーの効果には`PipelineEffects`で`ImageEffectPipeline`を渡す。以下は記録済みリストをコンパイルし、組込みシェーダーを指定する例である。レイヤーの記録と、入力画像がある場合の全画像の対応付けを省略している。

```csharp
using var layered = DrawingPipelineTemplate2D.Compile(layeredList,
    targetInfo, device.Caps);
var arguments = new GraphicsTemplateArguments()
    .Set(layered.Resources, resources)
    .Set(layered.EffectShaders!, null);
parent.Invoke(layered.Template,
    new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture>
    {
        [layered.Target] = target,
    }, arguments);
```

nullableな`EffectShaders`も必須引数である。省略すると挿入時に拒否し、nullなら組込み版を使う。外部の`ImageEffectShaders`を渡す場合は、その所有者もGPUの使用終了まで保持する。

任意の親グラフを変更する旧`Effects`コールバックと、外部の描画方式は互換経路に残す。テンプレート用のレイヤーに`Effects`を指定すると、宣言前に拒否する。`Effects`と`PipelineEffects`は同時に指定しない。

`Lumyte.Graphics.Drawing2D.RenderGraph`名前空間と直接Rendererの経路は保持する。既存のResourceManager参照も互換経路で扱い、任意の拡張を自動で再利用する定義へ変換する契約にはしない。

### 公開APIの差分

以下は基準コミットとの差分の抜粋である。型付き部品の接続と、元の記録からの直接コンパイルに必要な宣言を示す。

```diff
 namespace Lumyte.Graphics.Drawing2D.RenderGraph
 {
+    public sealed partial class DrawingPipelineTemplate2D : IDisposable
+    {
+        // 元の記録はコンパイル中だけ借用し、定義に必要な配列をコピーする。
+        public static DrawingPipelineTemplate2D Compile(DrawList2D list,
+            DrawingTargetInfo2D target, DeviceCaps capabilities,
+            CancellationToken cancellationToken = default,
+            Action<int, IGraphicsTextureView>? inputDiscovered = null);
+        // レイヤーの記録も直接受け取り、旧Effects指定は宣言前に拒否する。
+        public static DrawingPipelineTemplate2D Compile(RenderGraphDrawList2D list,
+            DrawingTargetInfo2D target, DeviceCaps capabilities,
+            CancellationToken cancellationToken = default,
+            Action<int, IGraphicsTextureView>? inputDiscovered = null);
+        // 部品作者は元の記録から共有する定義へ直接宣言する。
+        public static void Declare(GraphicsPipelineTemplateBuilder builder,
+            DrawList2D list, DrawingTargetInfo2D geometry,
+            GraphicsTemplateTexture target,
+            IReadOnlyList<GraphicsTemplateTexture> sampled,
+            GraphicsTemplateParameter<DrawingPipelineResources2D> resources,
+            DeviceCaps capabilities, CancellationToken cancellationToken = default,
+            Action<int, IGraphicsTextureView>? inputDiscovered = null);
+        public GraphicsPipelineTemplate Template { get; }
+        public GraphicsTemplateTexture Target { get; }
+        public IReadOnlyList<GraphicsTemplateTexture> Textures { get; }
+        public GraphicsTemplateParameter<DrawingPipelineResources2D> Resources { get; }
+        public GraphicsTemplateParameter<ImageEffectShaders?>? EffectShaders { get; }
+        public void Dispose();
+    }
     public sealed record LayerOptions2D
     {
+        // 既存のEffectsとは同時に指定しない。
+        public ImageEffectPipeline? PipelineEffects { get; init; }
     }
     public sealed record BackdropEffectOptions2D
     {
+        public ImageEffectPipeline? PipelineEffects { get; init; }
     }
+    public sealed class DrawingPipelineResources2D : IDisposable
+    {
+        public DrawingPipelineResources2D(IGraphicDevice device);
+        public void Dispose();
+    }
 }
 namespace Lumyte.Graphics.Pipelines
 {
     public sealed partial class CompiledGraphicsPipeline
     {
+        // 非同期準備と同期記録を同じ実行で行う。終了と送信は呼び出し側が行う。
+        public ValueTask RecordAsync(IGraphicsCommandBuffer commands,
+            CancellationToken cancellationToken = default);
     }
 }
```

型付き準備と参照確定後の準備を選ぶための宣言も追加する。

```diff
 namespace Lumyte.Graphics.Pipelines
 {
     public sealed class GraphicsTemplatePass
     {
+        // 構築中に指定し、固定参照に依存する準備の順序を選ぶ。
+        public GraphicsTemplatePass PrepareAfterShaderReferences();
     }
+    public readonly struct GraphicsPreparationValue<T> { }
+    public sealed class GraphicsPreparationPipeline<TInput, TOutput> { }
     public sealed class GraphicsPipelineTemplateBuilder
     {
+        // 最終結果の資源は実行ごとに保持し、GPUの使用終了後に解放する。
+        public GraphicsTemplatePass AddPass<TInput, TPayload>(string name,
+            GraphicsPreparationPipeline<TInput, TPayload> pipeline,
+            GraphicsTemplateParameter<TInput> input,
+            Action<GraphicsTemplateContext, TPayload> record)
+            where TPayload : class, IDisposable;
     }
+    public sealed class GraphicsPreparationPipelineBuilder<TInput>
+    {
+        public GraphicsPreparationValue<TInput> Input { get; }
+        public GraphicsPreparationValue<TResult> Stage<T, TResult>(string name,
+            GraphicsPreparationValue<T> input,
+            Func<GraphicsTemplatePreparationContext, T, TResult> operation);
+        public GraphicsPreparationValue<TResult> StageAsync<T, TResult>(string name,
+            GraphicsPreparationValue<T> input,
+            Func<GraphicsTemplatePreparationContext, T, CancellationToken,
+                ValueTask<TResult>> operation);
+        public GraphicsPreparationValue<TResult> SubPipeline<T, TResult>(string name,
+            GraphicsPreparationValue<T> input,
+            GraphicsPreparationPipeline<T, TResult> pipeline);
+        public GraphicsPreparationPipeline<TInput, TOutput> Compile<TOutput>(
+            GraphicsPreparationValue<TOutput> output);
+    }
 }
```

## 検討した代替案

比較した案と不採用理由は以下のとおりである。

- **レンダラー全体を一つの非同期処理で包む案**: 接続は少なく済むが、部品の差し替えと準備・描画の境界が見えなくなる。
- **準備済み資源をテンプレートへ保存する案**: 既存の準備を使えるが、再利用する定義が特定の実行の資源を保持してしまう。
- **準備をパイプラインの外で終える案**: 既存APIに近いが、同じ実行でキャンセルと開始済み処理の完了待ちを管理できない。

資源の宣言、型付き部品、中立計画の境界を接続する方法を採用する。既存の実行基盤とキューの管理を使い、GPU用の新しいスケジューラーは追加しない。

## 結果と影響

利用者は2D描画と画像効果を同じGraphicsテンプレートへ宣言できる。部品作者は型付きの準備処理とサブパイプラインを接続し、親グラフは展開後の処理をまとめてカリングする。

追加責務は以下のとおりである。

- 描画内容や資源の構造を変える場合は再コンパイルする。
- 実行ごとの画像、描画先、資源の所有者を明示的に渡す。
- GPUの使用終了を確認してから資源を解放する。
- 任意の旧コールバックや外部描画方式は互換経路で使う。

受け入れ条件として、複数実行の資源分離、不要な準備の抑止、固定参照と転送の順序を確認する。キャンセル、元例外の保持、部分構築の失敗、解放の再試行も確認する。レイヤーと背景効果は、直接描画との比較と独立した期待画素で検証する。

公開APIの利用例は外部アセンブリでもコンパイルし、NativeAOTでは実送信と画素の読戻しを確認する。ソフトウェアGPUでの確認を、実ハードウェアや全バックエンドでの保証に置き換えない。
