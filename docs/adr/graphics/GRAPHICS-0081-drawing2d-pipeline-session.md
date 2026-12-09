# ADR-GRAPHICS-0081: Rendererを描画定義としてSessionで資産を再利用する

- 状態: 採用
- 日付: 2026-12-08
- 基準コミット: `9be3a1171084744b13d28db631b68c0dd5eea2bb`
- 変更関係: 一部変更
- 変更元: [GRAPHICS-0073の決定](GRAPHICS-0073-drawing2d-pipeline-components.md#決定)、[CORE-0014のGraphicsの持ち越しと呼び出し側の同期](../core/CORE-0014-pipeline-session-state.md#graphicsの持ち越しと呼び出し側の同期)
- 変更対象: 2Dの実行間資産保持とSessionへの描画定義の受付
- 継続する判断: 方針と命令の分離、共通部品への展開、描画順序、外部入力の借用、呼び出し側のGPU同期

## 背景

2D描画の利用者は同じRendererで毎回異なる命令を描く。基準時点では各呼び出しが新しいTemplateを作るため、Rendererの共有だけではSessionの資産保持へ接続できない。描画定義を再利用するために、利用者へ別のTemplate構築を要求しない境界が必要である。

基準コミットの`src/Graphics/Lumyte.Graphics.Drawing2D.RenderGraph/DrawingRenderer2D.cs`の`Append`は、入力を解析してTemplateを構築し、その場で`Invoke`する。`src/Graphics/Lumyte.Graphics.Pipelines/GraphicsPipelineSession.cs`の`RecordAsync`は状態付きTemplateだけを受け付ける。`src/Graphics/Lumyte.Graphics.Pipelines/GraphicsPipelineBuilder.cs`の`SessionResourceKey`は定義と宣言の識別に依存するため、実行ごとに生成する定義を同じものと扱うだけでは安全な再利用にならない。

## 決定

Rendererの生成時にSessionを受け取り、そのSessionへ束縛する。Rendererを不変の描画定義として記録に渡し、専用の保持資産はSession内のRenderer所有スコープへ置く。利用者向けの2D Template型は追加せず、共通Pipelineに入力から宣言を生成する契約を追加する。解析、準備、転送、描画は同じ共通実行へ展開する。

### 利用者の変更前・変更後

変更前は各フレームでPipelineを構築する。以下は基準コードの呼び出しであり、デバイス、命令`list`、描画先`target`、サービス`resources`の生成を省略する。

```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;

using DrawingRenderer2D renderer =
    new StandardDrawingPipelineBuilder2D().Build(device.Caps);
// 以下をフレームごとに実行する。
using var pipeline = new GraphicsPipelineBuilder(device);
renderer.AppendTo(pipeline, list, target, resources);
using CompiledGraphicsPipeline plan = pipeline.Compile();
using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
await plan.RecordAsync(commands);
commands.Finish();
using IGraphicsSubmission submission = device.Queue.Submit([commands]);
await submission.WaitAsync();
// commands、plan、pipelineの破棄まで借用入力を生かす。
```

変更後は以下の提案APIを使う。RendererとSessionをフレームの外で作り、同じSessionを繰り返し使用する。入力資源の生成は変更前と同じく省略する。

```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;

await using var session = new GraphicsPipelineSession(
    device, new GraphicsSessionLayoutBuilder().Build(), new());
using DrawingRenderer2D renderer =
    new StandardDrawingPipelineBuilder2D().Build(session);
// 以下をフレームごとに実行する。
var input = new DrawingRecording2D(list, target, resources);
using (IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new()))
{
    await session.RecordAsync(renderer, input, commands);
    commands.Finish();
    using IGraphicsSubmission submission = device.Queue.Submit([commands]);
    await submission.WaitAsync();
}
// この後にのみ次の記録、ResetAsync、DisposeAsyncを行う。
// 入力資源はSessionの保持参照が解放されるまで生かす。
```

Sessionは記録だけを行い、送信と待機を行わない。空の状態レイアウトでも資産を再利用でき、履歴画像の宣言を必須としない。既存の`AppendTo`とTemplateを渡す`RecordAsync`は残す。

### 定義と一回実行の分離

Rendererは選択規則と不変の生成レシピを保持する。Templateに相当する役割はこの定義が担うが、命令数まで固定した解析済みグラフと同義にはしない。

実行経路は以下のとおりである。

```text
方針のBuild → 不変のRenderer
  → Session.RecordAsync(Renderer, 今回の入力, commands)
  → 入力のスナップショット、検査、選択規則の評価
  → 今回の共通Pipeline宣言と依存辺の生成
  → セッション資産の照合、全体のCompile
  → 必要な準備、転送、RecordAsync
  → 呼び出し側のFinish、Submit、実完了確認
```

責務は以下のように分ける。

- Rendererは命令列やネイティブ資源を所有せず、規則を登録順の最初の一致で選ぶ。利用者の規則は可変入力を捕捉しない。生成時に必須のSessionへ束縛し、能力情報もそのデバイスから取得する。
- SessionはRendererの定義識別と資産台帳を保持する。Rendererごとに独立した所有スコープを設け、資産、引数テーブル、記録済み実行を保持する。全スコープと履歴はSessionの容量予約を共有する。
- 一回実行は今回の入力、論理ハンドル、宣言、束縛、取消状態を持つ。過去の実行を捕捉した束縛は再利用しない。
- 命令列は記録開始時にスナップショット化する。記録終了までの並行変更は禁止し、画像などの外部資源は別途借用する。

別Sessionで同じ定義を使う例は以下のとおりである。`otherSession`と命令バッファの生成を省略する。

```csharp
await session.RecordAsync(renderer, input, commands);
// commandsの全使用を終了する。
// 別Sessionへ渡すと宣言・資源生成前に拒否する。
// await otherSession.RecordAsync(renderer, input, otherCommands);
// 方針だけを共有し、保持資産は独立する。
```

`Build`はGPU準備や描画を行わない。入力依存の検査は毎回行い、対応していない形式やデバイス能力をキャッシュ一致だけで受け入れない。

### 安定した識別と互換性

資産の識別には定義、挿入箇所、部品、資源の宣言位置を使う。実行ごとに生成するTemplateや論理ハンドルの参照一致を、実行間の識別として使わない。

照合の条件は以下のとおりである。

- 定義のルートはRendererのインスタンスである。別Rendererは同じ方針でも別定義とする。
- 挿入箇所は今回の共通builder内の呼び出し順序番号で識別する。同じ部品の二か所への挿入は可変資産を共有しない。順序変更後の内容未定義の一時資産は、今回の初期化と転送を必ず行ってから使用する。
- Rendererインスタンス、全体選択規則番号、実際の命令選択規則番号列、パス名、資源型・名前・容量と画像記述子を照合する。部品オブジェクトや依存辺そのものの同一性は照合しない。内容を継承しない互換な一時資産の再利用は実行計画の再利用を意味せず、依存辺と実行束縛は毎回生成する。
- 記述子、容量、型、ABI、デバイス世代、依存するシェーダーと画像の版を互換性検査へ含める。正規化した型付き入力をSHA-256で処理し、先頭128ビットの署名で一致を判定する。
- 内容を継承しないバッファと一時画像は必要な初期化と転送を行う。履歴画像以外の内容を暗黙に前回の結果として扱わない。

例えば命令を増やしてページ数が変わると、新しいページの資産を予約し、不要な旧資産を退役させる。描画順序、最初のページだけのClear、レイヤー境界、背景効果の読み取り範囲は変更しない。入力変更の例は以下のとおりである。

```csharp
await session.RecordAsync(renderer,
    new DrawingRecording2D(firstList, target, resources), firstCommands);
// firstCommandsの全使用終了後に実行する。
await session.RecordAsync(renderer,
    new DrawingRecording2D(changedList, resizedTarget, resources), nextCommands);
// 今回の命令を描き、サイズ依存の資産を再検査する。
```

解析結果とジオメトリの差分キャッシュはこの判断の保証に含めない。明示的な版契約がない入力は毎回解析し、互換な資産の実体とネイティブ準備を再利用する。互換性を宣言できない独自部品は毎回準備し、借用した所有者を自動的にSession所有へ変えない。

### 共通Pipelineへの接続

公開契約`IGraphicsPipelineDefinition<TInput>`を`Lumyte.Graphics.Pipelines`に置く。`DrawingRenderer2D`はDrawing2D側で実装し、下位のPipelinesからDrawing2Dへの依存を追加しない。Sessionは契約の`AppendTo`を一回呼び、渡した一回実行のbuilderだけをCompileして記録する。

組み込み部品の宣言経路は選択規則の番号、実際に選ばれた命令部品の順序、宣言されたパスと資源の構造から作る。共通builder内の呼び出し順序番号を加え、記述子と型も署名の入力に含める。保持する再利用照合データは各キー16バイト以内とする。

`DrawingPipelineResources2D`のシェーダーとパイプラインは借用した不変のサービスである。Sessionはサービスの保持参照を資産台帳へ登録し、準備を繰り返して生成しない。元の所有者をSessionへ移譲せず、別Sessionで共有しても可変バッファを共有しない。

既存のTemplate経路と新しい定義経路は同じ資産台帳、容量予約、失敗処理を使う。安定した定義ルートと宣言経路を共通builder内で今回の宣言へ対応付ける。既存の`SessionDefinition`へRendererを代入するだけの実装は、宣言識別の安定性を満たさない。

定義の契約は以下のとおりである。

- 渡されたbuilderを呼び出し中だけ借用する。保存、Compile、Record、Submit、別Sessionの起動は禁止する。
- 宣言中はGPU作業を行わず、非同期準備を共通実行のStageへ登録する。今回の入力を過去の実行へ束縛しない。
- 合成定義は同じbuilderへ2D、画像効果、他の描画を追加できる。各挿入箇所を区別し、ネストした独立実行を作らない。

異なるRendererと画像効果の合成には、同じbuilder上の`AppendDrawing`が`EffectImage`を返す。中間のネイティブ画像やviewを呼び出し側で用意しない。

変更前は、呼び出し側が中間画像のviewとsamplerを使う`listB`を作り、両方の画像入力に同一の記録開始前の状態を指定した。

```csharp
first.AppendTo(builder, listA, intermediateTarget, resources);
second.AppendTo(builder, listB, finalTarget, resources,
    imageInput: _ => intermediateTarget.Image);
```

変更後は、次の共通定義を`session.RecordAsync(definition, (listA, finalTarget), commands)`へ渡す。`first`と`second`は同じSessionで生成する。明示的な一回実行の`session.CreateBuilder()`にも同じ拡張メソッドを使える。

```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;

sealed class DrawingEffects(DrawingRenderer2D first, DrawingRenderer2D second,
    TextureDesc imageDescription, DrawingPipelineResources2D resources)
    : IGraphicsPipelineDefinition<(DrawList2D Commands, DrawingTarget2D Target)>
{
    public void AppendTo(GraphicsPipelineBuilder builder,
        (DrawList2D Commands, DrawingTarget2D Target) input,
        CancellationToken cancellationToken = default)
    {
        EffectImage image = builder.AppendDrawing(first, input.Commands,
            imageDescription, resources, cancellationToken: cancellationToken);
        EffectImage blurred = builder.AppendGaussianBlur(image, 3, 3);
        EffectImage output = builder.AppendDrawing(second, blurred,
            input.Target, resources, cancellationToken: cancellationToken);
    }
}
```

画像の契約は以下のとおりである。

- `imageDescription`は`TextureDesc`であり、`DrawingTargetInfo2D`ではない。正の幅と高さ、1 mip、1 layer、`Rgba16Float`、`RenderAttachment | Sampled`用途を要求する。中間画像は透明にClearし、画素原点は0、倍率は1、返すBoundsは`(0, 0, width, height)`とする。通常の命令列とレイヤー命令列を受け付ける。
- 値は表示線形・乗算済みアルファである。画像入力も同じ意味と形式、正のBoundsと画像寸法の一致を要求する。シーン線形値を暗黙にトーンマップしない。
- 画像入力は物理画素のBoundsの位置へ等倍のsource-overで描く。ぼかしで拡張された負の原点も保持し、最終宛先の`PixelOrigin`と寸法で切り取る。既に画像化した入力を`PixelScale`で再拡大せず、アルファを二重に乗算しない。
- 最終宛先は呼び出し側所有の`Rgba16Float`添付画像である。外部画像の記録開始前の状態とLoad/Clearを指定する。戻り値は宛先全体のBoundsを持つ同一グラフの`EffectImage`とし、さらに効果へ渡す場合だけ宛先にも`Sampled`用途が必要になる。
- 画像入力は一つの`DrawEffectImageCommand2D`として全体選択と命令選択へ渡す。選択された通常の準備、参照解決、Upload、転送、描画部品で実行する。ネイティブviewを模造せず、論理入力フィールドで共通ハンドルを直接結ぶ。独立した実行やCPUによる画像化を挟まない。
- 戻り値は今回のbuilder内だけで有効であり、次回のフレームへ持ち越さない。別グラフ、別Session、閉じた所有者、不正な画像記述子、色意味の不一致、入力と宛先の別名を宣言前に拒否する。命令解析と独自部品の宣言失敗後は今回のbuilderを破棄する。

```text
先行Rendererの宣言 → 管理された論理画像への添付書き込み
                    → 同一ハンドルを受け取る画像効果
                    → 共通グラフの依存辺とバリア
                    → 後段Rendererの論理画像描画 → 外部宛先
```

中間画像とそのviewは生成元RendererのSession内スコープに置く。別Renderer側へ子viewを保持して生成元画像の解放を妨げない。効果が生成する画像は受け側Pipelineが所有する。画像の宣言位置もRendererごとに区別し、他のRendererの宣言数変更で互換な中間画像を取り替えない。未使用の管理画像への描画は共通グラフで除去し、宣言時にはネイティブ資源を生成しない。画像効果の合成も内部資産の予測状態と容量予約を共用する。SessionはGPU完了を待たないため、次の記録と破棄の前に共通命令の全使用を終える。

- 不正な入力や宣言失敗では今回のbuilderを破棄する。途中の宣言を完成品として公開しない。

合成定義は同じSessionの`renderer.AppendTo(pipeline, list, target, resources)`を呼べる。異なるRendererもテクスチャを介して一つの保持記録へ合成できる。同じRendererの複数挿入も利用できる。各リソースと挿入は宣言時の所有スコープを保持し、引数テーブルもRenderer別に分離する。共通グラフは所有スコープを越えた画像の依存順序とバリアを計画する。明示的な一回実行のbuilderは`session.CreateBuilder()`で生成し、その実行資産は従来どおりplanが所有してSessionに保持しない。Sessionなし、別Session、閉じたSessionへの受付は拒否する。この経路にも安定した挿入識別を適用し、毎回のTemplate識別へ戻さない。既存の一回描画と画像状態の指定方法は維持する。

### 所有権、容量、失敗

GPUと記録済み命令の全使用終了は呼び出し側が保証する。SessionはCPU呼び出しの重複を拒否するが、GPU使用中かどうかを検出しない。

保持と解放の条件は以下のとおりである。

- 外部入力はビューやテーブルからの保持参照が残る間も生かす。差し替え後の記録が成功して旧参照の解放が終わるか、SessionのResetまたは破棄が成功するまで旧入力を破棄しない。
- RendererのDisposeは新規受付を閉じ、そのRendererを含む記録済み実行を退役させ、そのスコープの引数テーブルと資産を解放する。複数Rendererの共通記録は一つの再試行可能な退役所有者を共有し、参加Rendererの次の記録または破棄で一度だけ退役する。共通記録の全使用を先に終了する必要がある。他のRendererの独立した記録は退役させない。呼び出し側は先にGPUと記録済み命令の全使用を終える。他のRendererと履歴の資産は解放しない。解放失敗時はDisposeを再試行でき、成功後の再実行は何もしない。Session破棄は全スコープの受付を先に閉じて解放する。Resetは保持資産を解放するが未破棄Rendererの束縛を維持する。
- 資産と保持メタデータをSessionの既存容量制限へ計上する。生成前に予約し、容量超過を実行時エラーにする。部分生成に失敗した所有者も台帳へ残す。
- 記録失敗や取消では今回の候補を公開しない。命令を破棄して安全な使用終了を保証し、既存契約に従って`ResetAsync`してから再開する。
- 解放失敗した所有者と容量予約は台帳に残す。次のResetまたは破棄で未解放分だけを再試行する。

先の変更後の例は実完了を待ってから次回へ進む。待機の取消はGPU完了を意味しないため、待機が中断しただけで次回の記録やSession破棄を行うことは契約違反である。

### 再利用資産の同期状態と参照の寿命

Sessionは内部資産の最終状態とアクセス範囲も保持し、次回のバリア計画へ渡す。実体を再利用しても初期状態を未使用へ戻すと、前回のShaderReadから今回のCopyWriteへの依存を失うためである。内容の初期化判定と同期状態の持ち越しは分離し、保持状態があるだけで未初期化の読み取りを許可しない。

状態の扱いは以下のとおりである。

- 内部の画像とバッファは記録成功後の最終状態を資産キーで保存する。資産の退役とResetでは対応する状態も消去し、解放失敗時は未解放資産とともに保持する。
- 今回の最初の実アクセスがHostWriteなら、準備中の新しいHostWriteを起点とする。既に完了した前回のGPU読み取りを、このHostWriteの後へ再挿入しない。
- 借用入力は今回指定された初期状態を使う。Sessionの内部資産用の推定値で、外部入力の状態を上書きしない。
- 保存した状態は命令が順に実行されることを前提とする。記録失敗や命令破棄の後は安全な使用終了とResetを要求し、Session自身が送信の成否を推測しない。

先の変更後の例では、同じ命令数で色だけを変えてもUploadとCopyを再実行する。二回目以降のGPU側バッファは、前回のShaderReadから今回のCopyWriteへ必要なバリアを持つ。GPU完了待ちを省略できることは意味しない。

Sessionの予約が返す参照は実行寿命の検査を持つ。Validationのwriterはその検査を実行してから参照を取り出し、デバイスと登録世代を検査してネイティブwriterへ渡す。閉じた実行、未検証の参照、別デバイスの参照を許可する橋渡しにはしない。

### API差分

以下は基準コードに対する提案の宣言抜粋である。既存のTemplate受付と2種類の`AppendTo`は削除しない。

```diff
 namespace Lumyte.Graphics.Pipelines;

+// 不変の生成レシピ。入力や実行状態を定義内へ保存しない。
+public interface IGraphicsPipelineDefinition<in TInput>
+{
+    // pipelineは呼び出し中だけ借用し、宣言だけを追加する。
+    // 不正入力は例外にし、記録や送信を行わない。
+    void AppendTo(GraphicsPipelineBuilder pipeline, TInput input,
+        CancellationToken cancellationToken = default);
+}
+
 public sealed class GraphicsPipelineSession : IAsyncDisposable
 {
+    // 定義と入力は今回の記録中に借用する。
+    // null、不正宣言、重複CPU呼び出し、容量超過を拒否する。
+    // GPU同期、入力保持、失敗後のResetは本文の共通契約に従う。
+    // 明示的な一回実行へSession識別を付与する。
+    public GraphicsPipelineBuilder CreateBuilder();
+    public ValueTask RecordAsync<TInput>(
+        IGraphicsPipelineDefinition<TInput> definition, TInput input,
+        IGraphicsCommandBuffer commands,
+        CancellationToken cancellationToken = default);
 }
```

生成時のSessionを必須にし、能力情報はそのデバイスから取得する。

```diff
 public sealed class StandardDrawingPipelineBuilder2D
 {
-    public DrawingRenderer2D Build(DeviceCaps capabilities);
+    public DrawingRenderer2D Build(GraphicsPipelineSession session);
 }
 public sealed class DrawingPipelineBuilder2D
 {
-    public DrawingRenderer2D Build(DeviceCaps capabilities);
+    public DrawingRenderer2D Build(GraphicsPipelineSession session);
 }
```

2Dの受付型は命令と必須資源のnullをコンストラクターで拒否する。命令のスナップショットは構築時でなく受付時に作る。

```diff
 namespace Lumyte.Graphics.Drawing2D.RenderGraph;

+// 今回の借用入力。効果と画像状態の既定値は既存AppendToと同じ。
+public sealed class DrawingRecording2D
+{
+    public DrawingRecording2D(DrawList2D commands,
+        DrawingTarget2D target, DrawingPipelineResources2D resources,
+        ImageEffectShaders? effectShaders = null,
+        Func<IGraphicsTextureView, DrawingTextureInput2D>? imageInput = null);
+    public DrawingRecording2D(RenderGraphDrawList2D commands,
+        DrawingTarget2D target, DrawingPipelineResources2D resources,
+        ImageEffectShaders? effectShaders = null,
+        Func<IGraphicsTextureView, DrawingTextureInput2D>? imageInput = null);
+}
+
-public sealed class DrawingRenderer2D : IDisposable
+public sealed class DrawingRenderer2D : IDisposable,
+    IGraphicsPipelineDefinition<DrawingRecording2D>
 {
+    // 破棄済みの新規受付を拒否する。命令を保存しない。
+    public void AppendTo(GraphicsPipelineBuilder pipeline,
+        DrawingRecording2D input, CancellationToken cancellationToken = default);
+    // 既存AppendToにも安定した挿入識別を適用する。
+    // session.CreateBuilder()の一回実行はplan所有とし、Sessionに保持しない。
 }
```

画像効果と同じ戻り値を持つ拡張メソッドをDrawing2D側へ追加する。

```diff
+public static class DrawingPipelineExtensions
+{
+    // 透明な表示線形・乗算済みRgba16Float中間画像。SampledとRenderAttachmentを要求する。
+    public static EffectImage AppendDrawing(this GraphicsPipelineBuilder builder,
+        DrawingRenderer2D renderer, DrawList2D commands, TextureDesc imageDescription,
+        DrawingPipelineResources2D resources, ImageEffectShaders? effectShaders = null,
+        CancellationToken cancellationToken = default);
+    public static EffectImage AppendDrawing(this GraphicsPipelineBuilder builder,
+        DrawingRenderer2D renderer, RenderGraphDrawList2D commands, TextureDesc imageDescription,
+        DrawingPipelineResources2D resources, ImageEffectShaders? effectShaders = null,
+        CancellationToken cancellationToken = default);
+    // 入力Boundsを等倍で外部Rgba16Float宛先へsource-overし、宛先全体を返す。
+    public static EffectImage AppendDrawing(this GraphicsPipelineBuilder builder,
+        DrawingRenderer2D renderer, EffectImage input, DrawingTarget2D target,
+        DrawingPipelineResources2D resources, ImageEffectShaders? effectShaders = null,
+        CancellationToken cancellationToken = default);
+}
+
+// 画像入力の選択規則へ渡す命令。構築はAppendDrawingが行う。
+public sealed record DrawEffectImageCommand2D : DrawingCommand2D
+{
+    public EffectImage Image { get; }
+}
```

宣言抜粋では既存型のnamespace修飾を省略する。`DrawList2D`は`Lumyte.Graphics.Drawing2D`、`ImageEffectShaders`は`Lumyte.Graphics.ImageEffects`、`IGraphicsTextureView`は`Lumyte.Graphics.Abstractions`に属する。対応する効果や互換アダプターの範囲は既存`AppendTo`から拡張しない。

同期状態と参照検査の内部契約の差分は以下のとおりである。比較元は基準コミットの`src/Graphics/Lumyte.Graphics.Pipelines/GraphicsSessionAssets.cs`、`src/Graphics/Lumyte.Graphics.Pipelines/CompiledGraphicsPipeline.cs`、`src/Graphics/Lumyte.Graphics.Abstractions/ScopedGpuReference.cs`と`src/Graphics/Lumyte.Graphics.Validation/ValidationWriter.cs`である。

```diff
 namespace Lumyte.Graphics.Pipelines;

 internal sealed class GraphicsSessionAssets
 {
+    // 保有する内部資産だけの予測状態。内容の初期化を保証しない。
+    internal bool TryGetState(SessionSignature key,
+        out (TextureState State, BarrierScope Scope) state);
+    // 記録成功後に保存する。非保有キーは拒否する。
+    internal void PublishState(SessionSignature key,
+        (TextureState State, BarrierScope Scope) state);
 }

 public sealed partial class CompiledGraphicsPipeline
 {
+    // 今回割り当てた内部資産の最終状態だけをSessionへ渡す。
+    internal void PublishSessionStates();
 }
```

既存の`ScopedGpuReference<T>.Unwrap`をValidationから呼べるように、Abstractionsに次のfriend accessを追加する。公開の参照型は追加せず、Validationから生のbackendへの依存も追加しない。

```diff
+[assembly: InternalsVisibleTo("Lumyte.Graphics.Validation")]
```

writerのシグネチャは変えず、検査の順序を変更する。

```diff
 namespace Lumyte.Graphics.Validation;

 internal ref struct ValidationWriter<TWriter>
     where TWriter : IShaderValueWriter, allows ref struct
 {
+    // 実行寿命、デバイス、登録世代をこの順に検査してから書く。
     public void WriteReference<T>(IGpuRef<T>? value);
 }
```

### 保持する照合データ

Sessionが再利用判定のために保持する署名は、参照を含まない二つの`ulong`、計16バイトとする。辞書、集合、順序リストも署名を型付きで保持する。可変長の比較配列、記述子タプル、ボックス化した署名は保持しない。実行に必要な資源登録情報や宣言そのものはこの照合データとは区別する。

署名の入力には用途識別子、型、長さ、順序、出現位置、選択規則、記述子の全フィールドを含める。任意の参照は弱参照表で発行する一意の識別子を入力とし、参照のハッシュ値や値等価性で代用しない。文字列の境界、nullの有無、数値の全ビットを保持して、標準SHA-256へ逐次入力する。

128ビットへの切り詰めには、無視できるほど小さい確率的な衝突リスクがある。構造の完全比較による数学的な衝突ゼロ保証から、この確率的保証へ変更する。辞書の32ビットのバケット番号が衝突しても、署名の128ビット全体で等価性を判定する。Sessionを使わない呼び出しでは署名生成を行わず、公開呼び出し方は変わらない。

内部署名と逐次入力器は下位の`Lumyte.Graphics.Abstractions`へ置く。Pipelines、組み込み描画部品、テストだけに必要な内部参照を許可し、公開キー型や公開キー操作APIは追加しない。ネイティブ準備の内部取得操作も署名を直接受け取り、objectへ変換しない。

## 検討した代替案

比較した案は以下のとおりである。

- **2D Templateを別途公開する案**: 共通Templateを直接扱えるが、方針を保持するRendererと役割が重なる。Renderer自身を描画定義として受け付ける。
- **Rendererが資産キャッシュを所有する案**: 呼び出しは短くなるが、別Sessionの資産とGPU使用期間が混ざる。資産はSessionごとに所有する。
- **命令構造まで固定する案**: 静的解析を共有できるが、命令数やレイヤー構造の変更を制限する。方針を固定し、入力依存の展開は毎回行う。
- **解析結果も自動再利用する案**: 再計算を減らせるが、版契約がない可変参照の変更を検出できない。資産の再利用と計算の省略を分ける。

## 結果と影響

利用者はRendererを継続して使い、Sessionを明示的に追加する。2D用Templateの構築と所有権管理は増えない。共通Pipelineには入力から宣言を生成する公開契約が増える。

既存の一回描画、部品選択、レイヤーと背景効果の意味を維持する。従来のRetained描画キャッシュを暗黙に併用せず、共通Sessionの資産台帳を正本とする。解析やグラフ構築がゼロになること、GPU完了待ちが不要になることは保証しない。

受け入れ条件は以下のとおりである。

- 同一入力の反復で互換なバッファ、ビュー、テーブル、ネイティブ準備の生成回数が増えないことを、資産ごとの生成カウンターで確認する。
- 命令、画像、シェーダー世代、描画先サイズ、ページ数、レイヤー構造の変更で必要な資産が無効化され、結果が一回描画と一致することを確認する。
- 別Sessionに束縛したRenderer同士と同じ部品の二か所への挿入で、履歴と可変資産が混ざらないことを確認する。空命令、取消、破棄済みRenderer、不正な画像状態も確認する。
- 合成定義から2Dと画像効果を追加し、CompileとRecordが一回であり、個別のSubmitが発生しないことを確認する。
- 容量不足、準備失敗、途中記録失敗、解放失敗を注入し、旧状態の保持、Reset要求、未解放分だけの再試行、容量回収を確認する。
- 検証付きのVulkanとWgpuで複数回の記録・送信・完了待ち・画素照合を行い、再利用資産のアクセス状態と現在の入力が一致することを確認する。閉じた参照と別デバイスの参照がネイティブ書き込みへ到達しないことも確認する。
- 二つの実行で入力と命令バッファが独立し、旧入力を捕捉した束縛が残らないことを確認する。GPU同期は実バックエンドで別途確認し、管理コードの検査だけで保証しない。
