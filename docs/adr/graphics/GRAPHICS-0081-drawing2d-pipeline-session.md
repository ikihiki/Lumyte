# ADR-GRAPHICS-0081: Rendererが専用資産を所有しSessionで寿命と容量を管理する

- 状態: 採用
- 日付: 2026-12-08
- 基準コミット: `9be3a1171084744b13d28db631b68c0dd5eea2bb`
- 変更関係: 一部変更
- 変更元: [GRAPHICS-0073の決定](GRAPHICS-0073-drawing2d-pipeline-components.md#決定)、[CORE-0014のGraphicsの持ち越しと呼び出し側の同期](../core/CORE-0014-pipeline-session-state.md#graphicsの持ち越しと呼び出し側の同期)
- 変更対象: 2Dの実行間資産保持とSessionへの描画定義の受付
- 継続する判断: 方針と命令の分離、共通部品への展開、描画順序、外部入力の借用、借用入力の寿命

## 背景

2D描画の利用者は同じRendererで毎回異なる命令を描く。基準時点では各呼び出しが新しいTemplateを作るため、Rendererの共有だけではSessionの資産保持へ接続できない。描画定義を再利用するために、利用者へ別のTemplate構築を要求しない境界が必要である。

基準コミットの`src/Graphics/Lumyte.Graphics.Drawing2D.RenderGraph/DrawingRenderer2D.cs`の`Append`は、入力を解析してTemplateを構築し、その場で`Invoke`する。`src/Graphics/Lumyte.Graphics.Pipelines/GraphicsPipelineSession.cs`の`RecordAsync`は状態付きTemplateだけを受け付ける。`src/Graphics/Lumyte.Graphics.Pipelines/GraphicsPipelineBuilder.cs`の`SessionResourceKey`は定義と宣言の識別に依存するため、実行ごとに生成する定義を同じものと扱うだけでは安全な再利用にならない。

## 決定

Rendererの生成時にSessionを受け取り、そのSessionへ束縛する。Rendererを方針を保持する描画定義として記録に渡し、専用データへの参照と型付きアロケーターはRendererが直接保持する。Sessionの役割は寿命の登録、記録の受付と共有容量の予約に限り、Renderer資産を宣言署名で照合しない。利用者向けの2D Template型は追加せず、共通Pipelineに入力から宣言を生成する契約を追加する。解析、準備、転送、描画は同じ共通実行へ展開する。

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
await session.ExecuteAsync(renderer, input);
// この後にのみ次の記録、ResetAsync、DisposeAsyncを行う。
// 入力資源はSessionの保持参照が解放されるまで生かす。
```

Sessionはcommand bufferとsubmissionを内部管理し、記録、Finish、送信、実GPU完了待機と安全な解放を行う。空の状態レイアウトでも資産を再利用でき、履歴画像の宣言を必須としない。既存の`AppendTo`とTemplate入力の経路を維持し、公開実行APIはどちらも`ExecuteAsync`へ統一する。公開Record/RecordAsyncとRenderer.CompleteRetainedは提供しない。

### 定義と一回実行の分離

Rendererは選択規則と不変の生成レシピを保持する。Templateに相当する役割はこの定義が担うが、命令数まで固定した解析済みグラフと同義にはしない。

実行経路は以下のとおりである。

```text
方針のBuild → Sessionに束縛したRenderer
  → Session.ExecuteAsync(Renderer, 今回の入力)
  → 入力のスナップショット、検査、選択規則の評価
  → 今回の共通Pipeline宣言と依存辺の生成
  → 専用アロケーターへの型付き割り当て要求、全体のCompile
  → 必要な準備、転送、ExecuteAsync
  → 内部所有commandのFinish、Submit、実完了確認と解放
```

責務は以下のように分ける。

- 即時命令列のRendererは命令列を保存せず、規則と専用データの所有者を直接保持する。保持Sceneの解析スナップショットはノード別所有者が保持する。規則は登録順の最初の一致で選ぶ。利用者の規則は可変入力を捕捉しない。生成時に必須のSessionへ束縛し、能力情報もそのデバイスから取得する。
- SessionはRenderer所有者を寿命管理へ登録し、共有容量を予約する。Rendererごとのデータ参照、呼び出し位置別の専用アロケーター、物理割り当てとその同期状態を宣言キーの辞書へ置かない。即時経路の引数テーブル、viewと借用サービスの保持参照は今回の記録が所有し、記録の退役時に解放する。保持Scene経路の生の引数登録はRendererのノード所有者が保持し、実行スコープ付き参照だけを記録ごとに作る。
- 一回実行は今回の入力、論理ハンドル、宣言、束縛、取消状態を持つ。過去の実行を捕捉した束縛は再利用しない。
- 命令列は記録開始時にスナップショット化する。記録終了までの並行変更は禁止し、画像などの外部資源は別途借用する。

別Sessionで同じ定義を使う例は以下のとおりである。`otherSession`の生成を省略する。

```csharp
await session.ExecuteAsync(renderer, input);
// awaitから戻った時点でGPU完了済み。
// 別Sessionへ渡すと宣言・資源生成前に拒否する。
// await otherSession.ExecuteAsync(renderer, input);
// 方針だけを共有し、保持資産は独立する。
```

`Build`はGPU準備や描画を行わない。入力依存の検査は毎回行い、対応していない形式やデバイス能力をキャッシュ一致だけで受け入れない。

### 専用データと容量の再利用

Rendererは自身の所有者へ直接アクセスする。Sessionへグラフ全体の互換性を問い合わせず、選択規則番号、命令列、パス名、宣言全体の署名、SHAや記述子辞書による実行間の照合を行わない。

割り当ての条件は以下のとおりである。

- 同じRendererの挿入は今回の呼び出し順序ごとに別の専用所有者を使う。別Renderer、同じRendererの複数挿入、履歴画像は可変資産を共有しない。
- 所有者は型付きバッファの列と高水位容量を保持する。要求数が収まる場合は保有する物理割り当てを直接返し、不足する場合だけ安全な使用終了後に拡大する。命令数が`1 → N → 小さい数`へ変化しても、未管理値と参照なしシェーダーデータのバッファ容量を縮めない。
- 型、メモリ用途と許可操作はアロケーターの型付き経路を分ける。生成シェーダーデータではABIを指定するartifactも経路を分ける。これは型・ABIの異なる物理割り当てを誤用しないための生成条件であり、宣言全体を照合するキーではない。
- 不透明参照を含むシェーダーデータは物理要素数を要求数と一致させる。現在の依存メタデータが割り当て全体を追跡するため、大きな物理領域の末尾に旧テーブルへの参照を残したまま部分更新しない。寸法を公開する画像も幅、高さ、形式、mip、layer、用途の変更時には物理割り当てを作り直す。過去の記述子を辞書で検索しない。
- 即時命令列の内容は毎回初期化・転送する。順序や選択規則が変わって同じ型付き容量を使っても、前回の内容や過去の実行計画を引き継がない。現在の型付きStage契約と登録範囲の検査は維持する。
- 未使用の専用容量はResetまたはRendererの破棄まで所有者へ残す。増大した資産は生成前に共有容量へ予約し、容量不足を例外にする。Resetは容量を解放するが、生きているRendererの束縛を失わない。生存する束縛自体のメタデータ予約だけは破棄まで維持する。メタデータの予約を返すときは、所有者のリストの高水位配列も保持し続けない。

公開呼び出し方は同じであり、アロケーターやキャッシュを公開しない。

```csharp
await session.ExecuteAsync(renderer,
    new DrawingRecording2D(firstList, target, resources));
// awaitでGPU完了後に実行する。
await session.ExecuteAsync(renderer,
    new DrawingRecording2D(largerList, target, resources));
// GPU完了後に、小さい命令列でも保有容量を利用する。
await session.ExecuteAsync(renderer,
    new DrawingRecording2D(smallerList, target, resources));
```

即時命令列の解析とグラフの宣言は毎回行う。保持Sceneでは明示的なノード改訂で解析と転送を省略し、グラフ宣言は毎回行う。画素結果、描画順序、最初のページだけのClear、レイヤー境界、背景効果の読み取り範囲を変更しない。

### 共通Pipelineへの接続

公開契約`IGraphicsPipelineDefinition<TInput>`を`Lumyte.Graphics.Pipelines`に置く。`DrawingRenderer2D`はDrawing2D側で実装し、下位のPipelinesからDrawing2Dへの依存を追加しない。Sessionは契約の`AppendTo`を一回呼び、渡した一回実行のbuilderだけをCompileして記録する。

組み込み部品のRenderer経路では`SessionAssets`と引数テーブルのSessionキャッシュを使わない。現在の物理割り当て参照を専用所有者から受け取り、共通実行はその同期状態を直接更新する。Renderer用の命令選択署名、定義のルート署名、Template全体の署名は生成しない。

`DrawingPipelineResources2D`のシェーダーとパイプラインは借用サービスが直接所有する。今回の記録がその保持参照を受け取り、記録の退役時に返す。サービスをSessionへ移譲しない。Renderer内部の効果も宣言署名でネイティブ準備を検索せず、借用済みのモジュールがなければ今回の記録が生成・解放する。

独立した汎用TemplateとRenderer外で宣言する画像効果のSession経路は従来のキー照合を維持する。両経路は共有容量、失敗後のReset要求、借用入力の寿命だけを共用し、Renderer所有データを汎用キャッシュへ戻さない。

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

変更後は、次の共通定義を`session.ExecuteAsync(definition, (listA, finalTarget))`へ渡す。`first`と`second`は同じSessionで生成する。明示的な一回実行の`session.CreateBuilder()`にも同じ拡張メソッドを使える。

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

中間画像は生成元Rendererの専用所有者へ置き、そのviewは今回の共通記録が所有する。別Rendererの専用データへ子viewを保存して生成元画像の解放を妨げない。Renderer外の効果が生成する画像は受け側Pipelineが所有する。画像の割り当て位置もRendererの呼び出しごとに区別し、他のRendererの宣言数変更で中間画像を取り替えない。未使用の管理画像への描画は共通グラフで除去し、宣言時にはネイティブ資源を生成しない。画像効果の合成も内部資産の予測状態と容量予約を共用する。Sessionは共通命令のGPU完了まで待つため、await完了後に次の実行と破棄へ進める。

- 不正な入力や宣言失敗では今回のbuilderを破棄する。途中の宣言を完成品として公開しない。

合成定義は同じSessionの`renderer.AppendTo(pipeline, list, target, resources)`を呼べる。異なるRendererもテクスチャを介して一つの保持記録へ合成できる。同じRendererの複数挿入も利用できる。各リソースと挿入は宣言時の所有スコープを保持し、引数テーブルもRenderer別に分離する。共通グラフは所有スコープを越えた画像の依存順序とバリアを計画する。明示的な一回実行のbuilderは`session.CreateBuilder()`で生成し、その実行資産は従来どおりplanが所有してSessionに保持しない。Sessionなし、別Session、閉じたSessionへの受付は拒否する。保持記録は型付き専用所有者へ接続し、毎回のTemplate識別から保有データを検索しない。明示的な一回実行はplan所有のままとし、専用容量を持ち越さない。既存の一回描画と画像状態の指定方法は維持する。

### 所有権、容量、失敗

公開ExecuteAsyncは内部commandのGPU完了とhandle解放までを所有する。SessionはGPU待機と解放を含む全操作の重複を拒否する。借用資源を別の外部命令でも使う場合、その外部使用終了は呼び出し側が保証する。

保持と解放の条件は以下のとおりである。

- 外部入力はビューやテーブルからの保持参照が残る間も生かす。差し替え後の記録が成功して旧参照の解放が終わるか、SessionのResetまたは破棄が成功するまで旧入力を破棄しない。
- RendererのDisposeは新規受付を閉じ、そのRendererを含む記録済み実行を退役させ、その所有者の専用資産を解放する。即時経路の今回の引数テーブルとviewも共通記録の退役時に解放する。保持Sceneの生登録と借用入力の保持参照はノードの変更、ResetまたはRenderer破棄まで保持する。複数Rendererの共通記録は一つの再試行可能な退役所有者を共有し、参加Rendererの次の記録または破棄で一度だけ退役する。共通記録の全使用を先に終了する必要がある。他のRendererの独立した記録は退役させない。呼び出し側は先にGPUと記録済み命令の全使用を終える。他のRendererと履歴の資産は解放しない。解放失敗時はDisposeを再試行でき、成功後の再実行は何もしない。Session破棄は全スコープの受付を先に閉じて解放する。Resetは保持資産を解放するが未破棄Rendererの束縛を維持する。
- 資産と保持メタデータをSessionの既存容量制限へ計上する。呼び出し所有者、型付き経路、割り当て位置は、未使用でネイティブ生成に到達しない場合も保持前に予約する。今回のview、sampler、テーブルとネイティブ準備も生成前に予約する。容量超過を例外にし、失敗した所有者と予約は再試行可能な寿命へ残す。
- 送信前の失敗・取消では候補を公開しない。送信後の取消は取消不能のGPU待機を終えてから伝え、成功GPU状態と保持改訂は取消通知前に公開する。完了不明の失敗では内部handleと資産を保持し、`ResetAsync`または`DisposeAsync`で非同期drainと解放を再試行する。同期plan Disposeは使用中の資産を解放せず拒否する。
- 解放失敗した所有者と容量予約は台帳に残す。次のResetまたは破棄で未解放分だけを再試行する。

先の変更後の例ではExecuteAsyncが実完了まで待つ。呼び出し側が待機取消を理由に内部所有権を放棄する経路は設けない。借用deviceはSessionとplanが破棄しない。

### 再利用資産の同期状態と参照の寿命

Rendererの専用所有者は物理割り当ての最終状態とアクセス範囲を直接保持し、次回のバリア計画へ渡す。実体を再利用しても初期状態を未使用へ戻すと、前回のShaderReadから今回のCopyWriteへの依存を失うためである。内容の初期化判定と同期状態の持ち越しは分離し、保持状態があるだけで未初期化の読み取りを許可しない。

状態の扱いは以下のとおりである。

- 専用画像とバッファはGPU実行成功後の状態を保有割り当てへ直接保存する。バッファのバリア、コピーと参照は今回の要求範囲を使い、保有容量まで暗黙に広げない。縮小後の未使用末尾には以前のアクセスが残るため、割り当ての保守的なアクセス範囲の和も保持して将来の容量内拡大へ備える。再生成とResetでは状態を消去し、解放失敗時は未解放資産とともに保持する。
- 今回の最初の実アクセスがHostWriteなら、準備中の新しいHostWriteを起点とする。既に完了した前回のGPU読み取りを、このHostWriteの後へ再挿入しない。
- 借用入力は今回指定された初期状態を使う。Sessionの内部資産用の推定値で、外部入力の状態を上書きしない。
- 保存した状態は命令が順に実行されることを前提とする。実行失敗の後は必要なdrainとResetを要求し、Sessionは内部submissionの実完了を確認してから状態を公開する。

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
+    public ValueTask ExecuteAsync<TInput>(
+        IGraphicsPipelineDefinition<TInput> definition, TInput input,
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

同期状態と参照検査の内部契約の差分は以下のとおりである。`GraphicsSessionAssets`のキー操作は汎用Sessionにのみ残し、Rendererは専用の物理割り当てへ状態を直接保存する。比較元は基準コミットの`src/Graphics/Lumyte.Graphics.Pipelines/GraphicsSessionAssets.cs`、`src/Graphics/Lumyte.Graphics.Pipelines/CompiledGraphicsPipeline.cs`、`src/Graphics/Lumyte.Graphics.Abstractions/ScopedGpuReference.cs`と`src/Graphics/Lumyte.Graphics.Validation/ValidationWriter.cs`である。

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

### 汎用Sessionに残る照合の範囲

Renderer専用所有者は署名も照合辞書も保持しない。資産の衝突確率に依存するRendererの契約は設けない。

Renderer外で宣言する汎用Template、画像効果、履歴画像には既存のSession資産キャッシュを残す。汎用の資産、view、ネイティブ準備と引数テーブルの再利用キーは引き続きSHA-256を128ビットへ切り詰めた16バイト以下の内部署名を使い、汎用経路の確率的衝突と互換性の条件を変更しない。例えば`AppendDrawing → AppendOpacity → AppendDrawing`では、中央のRenderer外の効果に汎用照合が残るが、前後のRendererのバッファ、viewとテーブルはそのキャッシュへ入らない。Renderer内部に展開するレイヤー効果は専用経路へ従う。

現在の宣言内で行う型付きStageの記述子検査、論理ハンドルの同一性検査、登録範囲の検査、参照やsamplerの重複排除は残す。これらは一回の実行の正当性検査であり、過去のRenderer資産を照合して選ぶ処理ではない。公開のキー型、アロケーター操作や別の2D Template APIは追加しない。

## 検討した代替案

比較した案は以下のとおりである。

- **2D Templateを別途公開する案**: 共通Templateを直接扱えるが、方針を保持するRendererと役割が重なる。Renderer自身を描画定義として受け付ける。
- **SessionがRendererの宣言全体を照合する案**: 毎回の署名と互換性比較を要求し、保有済みのデータへ戻るために再検索が必要になる。Rendererが型付き専用割り当てを直接所有し、Sessionへは寿命と容量だけを登録する。
- **命令構造まで固定する案**: 静的解析を共有できるが、命令数やレイヤー構造の変更を制限する。方針を固定し、入力依存の展開は毎回行う。
- **解析結果も自動再利用する案**: 再計算を減らせるが、版契約がない可変参照の変更を検出できない。資産の再利用と計算の省略を分ける。

## 結果と影響

利用者はRendererを継続して使い、Sessionを明示的に追加する。2D用Templateの構築と所有権管理は増えない。共通Pipelineには入力から宣言を生成する公開契約が増える。

既存の一回描画、部品選択、レイヤーと背景効果の意味を維持する。従来のRetained描画キャッシュを暗黙に併用せず、Renderer専用所有者の参照を正本とする。解析やグラフ構築がゼロになること、GPU完了待ちが不要になることは保証しない。

受け入れ条件は以下のとおりである。

- 同一入力と容量内の増減で専用バッファを再生成しないことを確認する。viewとテーブルの生成回数は固定しない。Renderer経路に宣言署名、SHA、永続照合辞書がないことを検査する。
- 命令、画像、シェーダー世代、描画先サイズ、ページ数、レイヤー構造の変更で必要な資産が無効化され、結果が一回描画と一致することを確認する。
- 別Sessionに束縛したRenderer同士と同じ部品の二か所への挿入で、履歴と可変資産が混ざらないことを確認する。空命令、取消、破棄済みRenderer、不正な画像状態も確認する。
- 合成定義から2Dと画像効果を追加し、CompileとRecordが一回であり、個別のSubmitが発生しないことを確認する。
- 容量不足、準備失敗、途中記録失敗、解放失敗を注入し、旧状態の保持、Reset要求、未解放分だけの再試行、容量回収を確認する。
- 検証付きのVulkanとWgpuで複数回の記録・送信・完了待ち・画素照合を行い、再利用資産のアクセス状態と現在の入力が一致することを確認する。閉じた参照と別デバイスの参照がネイティブ書き込みへ到達しないことも確認する。
- 二つの実行で入力と命令バッファが独立し、旧入力を捕捉した束縛が残らないことを確認する。GPU同期は実バックエンドで別途確認し、管理コードの検査だけで保証しない。

### 保持Sceneの差分転送

変更前の`DrawList2D`入力は毎回解析と全ページ転送を行う。これは即時モードとして残す。
変更後は`DrawingScene2D`の安定ノードIDと`ContentRevision`、`PropertyRevision`を使い、未変更ノードの配列を再直列化しない。
利用者は`scene.Borrow()`の`DrawingSceneReadLease2D`を共通定義の入力にし、非同期準備完了まで借用を保つ。

```csharp
// 共通定義のAppendTo内。外部targetへの直接描画では余分な即時Renderer転送を含まない。
renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
// または同じ論理グラフで画像効果へ渡す。
EffectImage image = builder.AppendDrawing(renderer, input.Scene, imageDescription,
    resources, cancellationToken);
EffectImage blurred = builder.AppendGaussianBlur(image, 3, 3);
builder.AppendDrawing(second, blurred, input.Target, resources,
    cancellationToken: cancellationToken);
```

`await session.ExecuteAsync(definition, (lease, target))`が内部commandの生成、記録、Finish、Submit、実GPU完了待機を所有する。
成功GPU完了時だけ保持内容を自動確定する。利用者向けのCompleteRetainedやcommand buffer引数は追加しない。
送信前の失敗・取消とcull済みページはcleanにしない。送信後の取消でも実行が成功した内容は確定し、安全な解放後に取消を通知する。
Resetは内容を無効化して次回全転送し、未破棄Rendererの束縛を維持する。未使用の管理画像は共通グラフでcullでき、準備が実行されなかったページを完了確認でcleanにしない。

各安定ノードは独立したページ領域を直接所有する。局所変更ではそのノードのページだけを再解析・転送し、未変更ノードは幾何アップロードとCopyBufferと引数slot再書込みを行わない。
これはノード・ページ粒度であり、ノード内の命令単位・最小バイト差分は保証しない。構造変更や容量増加は影響ページの全転送へ退避できる。
未変更ノードの順序変更は描画順だけを変更し、削除ノードの領域は解放する。不透明参照配列は削除済み参照を末尾へ残さないよう要求数と物理数を一致させる。
root/uniformのdriver転送、効果や他の即時Rendererの転送は別であり、共通記録全体の転送ゼロとは言わない。

保持引数ページは生のネイティブ登録を所有し、各実行には新しいスコープ付き参照と依存メタデータを渡す。
現在の明示slotに対するresource、offset、count、access、ABIの変更だけを書き直し、同一登録を再Writeしない。
不変のテーブル容量を超える場合は影響ページを作り直す。slot番号固定は再割り当て後のBDA固定を意味しない。
ノードIDの所有辞書と登録slotの更新は宣言全体の資産署名照合ではない。RendererのSHA・定義署名は復活させない。
解析スナップショット、slotメタデータ、ページとネイティブ準備を共有容量へ計上し、解放失敗時は所有者を再試行可能に残す。

最初の保持Scene経路は標準部品とSceneのtransform/clip、Sessionの`ExecuteAsync`に限定する。
custom選択規則と明示的な一回builderは保持Scene入力を拒否し、従来の即時flat/layer入力は維持する。
Scene内の画像は元の借用viewを使い、記録開始時にSampled/ShaderReadとする。画像、samplerとサービスはGPU使用と保持参照の解放まで生かす。
汎用TemplateとRenderer外の効果の既存16バイト以下の署名照合は引き続き独立して残す。

### CoreによるGPU実行のステージ化

通常実行は一つのCore実行計画で、`create-commands`、`prepare-allocations`、各`prepare-*`、
各`draw-*`、`exports`、`finish-commands`、`submit`、`gpu-wait`、`publish`、`cleanup`を進める。
各Startが実処理を行い、GPU待機は実完了後にだけCoreの完了tokenを通知する。別のスケジューラーは設けない。
最後の三つはCoreのcleanup stageとAlways依存を使い、先行処理の失敗・取消後も退役を試みる。
未送信なら待機は何もせず、公開はGPU成功時にだけ行う。完了不明の解放は拒否して所有者を保持する。
送信後の末尾を取消で抑止しないため、所有実行のCore tokenはNoneとし、送信前の明示検査と準備のtokenで取消を扱う。
正常時のhandle解放もCore stageで行うが、失敗時の最後のfinallyと非同期drain再試行は外側に残す。
したがって所有権保護の全処理まで文字どおりステージ化したとは言わない。公開ExecuteAsyncとGPU完了保証は変えない。
