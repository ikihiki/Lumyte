# ADR-CORE-0014: 実行間の状態をセッションで保持し差分更新する

- 状態: 提案
- 日付: 2026-12-07
- 基準コミット: `bfcf82df353119d83de2d5597a3309f8481e103f`
- 変更関係: 一部変更
- 変更元: [CORE-0010の決定](CORE-0010-cpu-pipeline-execution-builder.md#決定)、[GRAPHICS-0074の決定](../graphics/GRAPHICS-0074-contract-based-graphics-pipelines.md#決定)
- 変更対象: CPUの実行間状態とGraphicsの管理対象資源の持ち越し、送信と解放の所有権
- 継続する判断: 不変のテンプレート、一回実行の計画、部品ごとの資源契約、外部入力の借用

## 背景

パイプラインの利用者は履歴、計算結果、キャッシュ、再利用バッファを複数の実行で使いたい。現在は実行ごとの分離と外部所有者による保持が中心であり、持ち越す状態の更新や無効化を利用者が調整する。単純な全量コピーや実行ごとのGPU完了待ちは処理の重なりを失わせる。

基準コミットの実装で確認できる境界は以下のとおりである。

- `src/Core/Lumyte.Pipelines.Execution/CpuPipelineTemplate.cs`の`Pin`は不変の定義を共有する。
- `src/Core/Lumyte.Pipelines.Execution/CpuTemplateBinding.cs`の`CreateInstance`は容量を予約して新しい一回実行を作る。
- `src/Graphics/Lumyte.Graphics.Pipelines/GraphicsPipelineBuilder.cs`の`Retain`は所有者を保持するが、送信を行わない。
- `src/Graphics/Lumyte.Graphics.Pipelines/CompiledGraphicsPipeline.cs`の`RecordAsync`と`GetFinalTextureState`は記録と最終状態を扱う。
- `src/Graphics/Lumyte.Graphics.Abstractions/IGraphicsQueue.cs`の`Submit`は完了ハンドルを返す。`IGraphicsSubmission.WaitAsync`の取消はGPU処理を取り消さない。

## 決定

状態の所有者としてセッションを追加し、定義、セッション、各実行を分離する。状態は型付きのスロットで宣言し、実行は公開済み世代を借用して変更分だけを候補へ書く。CPUの更新は成功時に一括公開し、Graphicsは同じ所有原則に送信証跡とGPU依存を加える。

### 利用者の変更前・変更後

同じ累積値を二回更新する例を示す。変更前には専用の状態管理APIがなく、利用者が値と更新順序を管理する。以下は基準コードでも利用できる通常のC#による代替手段であり、処理をパイプラインへ登録する部分は省略する。

```csharp
int total = 0;
int Update(int delta)
{
    int candidate = checked(total + delta);
    total = candidate;
    return total;
}
Update(2);
Update(3); // 5。並行実行と複数の値の一括更新は利用者の責務。
```

変更後は以下の提案APIを使う。`binding`は後述する入力型を受け取り、`Accumulate`を呼ぶCPUテンプレートの登録結果とする。Executionの構築、テンプレート構築と登録は既存APIを使い、ここでは省略する。

```csharp
using Lumyte.Pipelines;
using Lumyte.Pipelines.Execution;

var layout = new PipelineStateLayoutBuilder();
PipelineStateSlot<int> total = layout.State("total", 0);
await using var session = new PipelineSession(layout.Build(), new());

int Accumulate(PipelineStateInput<int> input)
{
    int next = checked(input.State.Read(total) + input.Input);
    input.State.Write(total, next);
    return next;
}
// bindingの型はCpuTemplateBinding<PipelineStateInput<int>, int>。
await session.ExecuteAsync(binding, 2);
int result = await session.ExecuteAsync(binding, 3); // 5。
```

同じテンプレートとスロット定義から別のセッションを作れば初期値から始まる。テンプレート内のスロット識別は不変であり、実行中の値やセッションをクロージャーへ捕捉しない。

### 状態の種類と所有者

状態を次の三種類へ分け、意味の違いを保持する。

- 継続状態は処理結果の正しさに関わる。明示的なリセット以外で勝手に追い出さない。
- キャッシュは欠落しても同じ結果を再計算できる。容量不足時の追い出しを許可する。
- 再利用資源は内容を継承しない。利用終了した領域だけを再利用し、必要な初期化を宣言する。

`PipelineStateSlot<T>`は定義に属する型付き識別子であり、実体ではない。別のレイアウトのスロット、既定値、破棄済み実行の操作は実行時に拒否する。文字列名は診断と定義時の重複検査にだけ使い、実行時の検索キーにしない。

一般の参照型は不変値として扱う。`Read`の返り値を直接変更することは禁止し、変更が必要なら作者が別の候補を作る。自動的な深いコピーや外部副作用の巻き戻しは保証しない。

専有所有者を含む値には、定義時に解放関数を渡す。新しい専有値の`Write`成功で実行へ所有権を渡し、同じ実体の二重移譲を拒否する。変更のない値は`Write`せず世代を共有する。初期値は不変の借用値であり、専有資源の初期状態には空値を使う。

以下の例は一回の候補更新と失敗を示す。例外時は`total`の公開値を変えない。

```csharp
int Fail(PipelineStateInput<int> input)
{
    input.State.Write(total, 100);
    throw new InvalidOperationException();
}
// Failを実行するbindingをExecuteAsyncへ渡しても、前の公開値は残る。
```

同一実行内では`Read`は開始時の公開値を返し、`Write`を読んで返さない。各スロットの更新者は一つとし、二回目の`Write`は`InvalidOperationException`にする。並列部品は別スロットへ書き、同一スロットの集約は明示的な合流部品で行う。

### 成功、取消、公開の順序

同じセッションの更新実行は受付順に直列化する。別セッションは独立して進行し、共有した利用者サービスのスレッド安全性までは保証しない。

実行の状態遷移は以下のとおりである。

```text
受付と容量予約 → 公開世代の借用 → 一回実行 → 全部品の終了
  → 成功と候補の検査 → 変更スロットの一括公開 → 旧世代の退役
  → 失敗または取消 → 候補の退役、公開世代を維持
```

CPUの全終端と後始末が終了するまで公開しない。結果が先に生成されても公開条件にはならない。公開の排他区間では利用者コードや解放関数を呼ばず、検査済みの参照を差し替える。

取消と公開は同じ排他区間で順序を確定する。取消が先なら公開せず、公開が先なら成功結果を返す。解放失敗で公開を巻き戻さず、失敗した所有者と容量予約を退役台帳に残す。

`ResetAsync`は先行実行の後に新しい初期世代を公開する。セッションの破棄は新規受付を閉じ、既存実行と実使用の終了を待って解放する。解放失敗は呼び出し元へ返し、再度の`DisposeAsync`で未解放分だけを再試行できる。

### キャッシュと再利用資源

キャッシュと再利用資源にも継続状態と同じ容量、世代、退役台帳を使う。キャッシュのキー、互換性判定、再利用資源の初期化は作者が指定する。単なる型一致を内容の互換性と見なさない。

この判断では低水準の公開APIを増やさず、キャッシュとプールの作者は不変の索引を`State`として保持する。破棄可能な項目の追い出しは次の索引候補を作り、索引内の子所有者は外部の共有所有者が保持し、索引値から暗黙に再帰解放しない。子の参照数、容量、退役はその共有所有者の責務とする。セッションが自動管理する単位は各スロットへ移譲した値だけである。GPU資源は次節の専用経路を使い、通常の管理対象値に隠して更新しない。

### Graphicsの持ち越しと送信境界

Graphicsにもセッションを追加するが、資源契約とバリア計画はGraphicsアセンブリに残す。共通の世代管理は`Lumyte.Pipelines`へ置き、CPU実行器とGraphics実行器が内部の受付、公開、退役処理を使う。CoreからGraphicsへの参照は追加しない。

Graphicsの実行は次の経路で処理する。

```text
状態宣言 → 不変テンプレート → セッションの入力投影
  → Invoke → 全体のCompile → 準備とRecordAsync
  → commands.Finish → セッションによるSubmit
  → 次回入力への依存付き公開 → 完了確認 → 旧世代と一時資源の解放
```

履歴画像の最小例を以下に示す。`device`、`description`と`template`の構築は省略する。テンプレートの入力型、履歴取得と出力先は後述の提案APIに一致させる。

```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

var states = new GraphicsSessionLayoutBuilder();
GraphicsHistoryTextureSlot history = states.HistoryTexture(
    "history", description, maxVersions: 3);
await using var session = new GraphicsPipelineSession(device, states.Build(), new());
// templateの型はGraphicsPipelineTemplate<GraphicsStateInput<float>, int>。
await session.SubmitAsync(template, 0.5f);
await session.SubmitAsync(template, 0.7f); // この例は毎回全上書きするため履歴入力なし。
```

部品の入力投影では`frame.State.Read(history)`から前回画像と初期状態を得る。初回は`HasValue == false`であり、履歴なしのテンプレートを選ぶ。資源スキーマは静的なので、存在しない画像を必須のネイティブフィールドへ投影して分岐で隠すことはできない。呼び出し側は初回用と履歴あり用のテンプレートを用意し、初回送信の成功後に後者へ切り替える。`frame.State.WriteTarget(history)`は別の出力領域を返し、これを入力部品のネイティブ資源フィールドで宣言する。以下は投影に使う関数の抜粋である。

```csharp
GraphicsHistoryTexture ReadHistory(GraphicsStateInput<float> frame)
    => frame.State.Read(history);
IGraphicsTexture GetDestination(GraphicsStateInput<float> frame)
    => frame.State.WriteTarget(history).Texture;
```

テンプレートは返された画像、状態、同期範囲を既存の`GraphicsInputStage`の資源契約へ投影する。入力部品の契約、初回分岐と出力書込みを省略して、任意の関数からGPUアクセスを推測する経路は作らない。出力領域には自動クリアを保証せず、読み出す範囲を全て初期化する書込みを契約に宣言する。

以下は初回にも使える全上書きのテンプレート例である。`description`は単一ミップ、単一レイヤーのカラー添付画像とし、`history`は上のスロットを使う。初回の不在画像を取得せず、出力のproducerと永続書込みを契約に結び付ける。

```csharp
var descriptor = GraphicsResourceDescriptor.Texture(description);
var native = new GraphicsNativeResourceField<GraphicsStateInput<float>, IGraphicsTexture>(
    "destination", descriptor, f => f.State.WriteTarget(history).Texture,
    f => new GraphicsResourceInitialState(f.State.WriteTarget(history).State,
        f.State.WriteTarget(history).Scope));
var logical = new GraphicsResourceField<HistoryPayload, IGraphicsTexture>(
    "image", descriptor, p => p.Image);
var shape = new GraphicsShape<HistoryPayload>([logical]);
var rootContract = new GraphicsStageContract<GraphicsStateInput<float>, HistoryPayload>(
    new GraphicsShape<GraphicsStateInput<float>>([native]), shape,
    [new GraphicsResourceOrigin(logical, GraphicsResourceSource.Field(native))], [],
    GraphicsStageEffects.None,
    inputProjection: p => new HistoryPayload(p.Resource(native)));
var scope = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
var view = new TextureViewDesc { MipLevelCount = 1, ArrayLayerCount = 1 };
var writeContract = new GraphicsStageContract<HistoryPayload, HistoryPayload>(
    shape, shape,
    [new GraphicsResourceOrigin(logical, GraphicsResourceSource.Field(logical))],
    [new GraphicsResourceAccess(logical, GraphicsAccessKind.Write,
        TextureState.ColorAttachment, scope, new GraphicsResourceRange(view), discard: true)],
    GraphicsStageEffects.None,
    exports: [new GraphicsResourceExport(logical, TextureState.ColorAttachment, scope)]);
var write = new GraphicsRecordingStage<HistoryPayload, HistoryPayload>(writeContract,
    (context, value) =>
    {
        var target = context.Output(logical);
        using var encoder = context.BeginRenderPass(new GraphicsStageRenderPassDesc
        {
            ColorAttachments = [new GraphicsStageColorAttachmentDesc
            {
                Texture = target, ViewDesc = view,
                LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store,
                ClearValue = new ClearColor(0, 0, 0, 1),
            }],
        });
        return new HistoryPayload(target);
    });
var builder = new GraphicsPipelineTemplateBuilder();
var input = builder.Input(new GraphicsInputStage<GraphicsStateInput<float>, HistoryPayload>(rootContract));
var output = builder.Stage("retain-clear", input, write);
using var clearTemplate = builder.Compile<GraphicsStateInput<float>, HistoryPayload>(output);
await session.SubmitAsync(clearTemplate, 0.5f);

sealed record HistoryPayload(GraphicsResourceValue<IGraphicsTexture> Image);
```

`WriteTarget`は入力投影より前に予約済みの領域を返すだけであり、取得関数から新しく確保しない。履歴ありの部品では別のネイティブフィールドへ`Read(history)`の画像と状態を投影し、Readアクセスと書込み先を同じ契約へ宣言する。履歴なしのテンプレートにはそのフィールドを置かない。

実行器は以下を保証する。

- 入力と出力の実体を別にし、使用中の世代を上書きしない。領域の再利用は最終使用の完了後だけにする。
- 出力を永続化する書込みを観測可能な効果として最終計画へ登録する。カリングされた更新を成功した更新として公開しない。
- 宣言した書込みと実際に記録したproducerを照合する。未記録、記録失敗、未送信では候補を公開しない。
- 各領域の状態と同期範囲は、読取りだけの利用も含め、受理した全送信の`GetFinalTextureState`と`GetFinalScope`で更新する。次の入力はproducer時点ではなく直前の利用後の状態を使う。最終利用者の完了依存も領域ごとに更新し、producerの完了だけでは再利用しない。外部へ持ち出して状態を変えた画像を、そのまま再入力しない。
- セッションがコマンドバッファ、計画、内部資源、送信ハンドルを所有する。外部入力は従来どおり借用であり、呼び出し側も実使用終了まで保持する。

`SubmitAsync`はGPU実完了ではなく、送信受理と依存付き公開までを返す。次回は前回の送信成功を待つが、毎フレームCPUからGPU完了を待たない。同一デバイスの同一キューに限定し、キュー順序と計画された資源バリアで読取りを順序付ける。異なるキューや外部送信との自動連携は行わない。

CPUから読める状態はGPU実完了後にだけ確定する。未完了画像の依存付き公開を、CPU計算結果の成功と混同しない。先行送信が失敗した場合はその世代と依存世代を無効にし、新規送信を止める。初期状態へのリセットは安全な完了または信頼できるデバイス世代の終了後に行う。

送信直前までの取消は候補を破棄する。送信後の取消は受付済みのGPU処理と公開を取り消さず、成功した受付を返す。受理の有無が不明な例外では新規受付を停止し、候補を隔離する。取消を解放の根拠にしない。

サイズ、形式、デバイス世代の変更は暗黙に互換と見なさない。異なる記述子を使う場合は新しいレイアウトとセッションを作る。`ResetAsync`は同じ記述子の履歴を空に戻す。デバイス喪失時の内容保持は保証しない。

### 速度とメモリーの契約

保持のために毎回グラフを作り直したり全状態を複製したりしない。スロット番号と型検査情報を定義時に解析し、実行では番号による配列参照と変更索引を使う。任意の部品本体から更新先を推測せず、Write時に変更索引へ追加する。

速度と容量の条件は以下のとおりである。

- 継続状態の内容を自動コピーしない。変更のない所有者と不変値は世代間で共有する。
- 公開処理は変更スロット数に比例させる。診断を無効にした通常実行で、全スロットの列挙や文字列辞書の構築を追加しない。
- 変更索引、実行管理領域、GPU領域を容量内で再利用する。既存の一回実行が持つ割当てと、状態管理が追加する割当ては分けて評価する。
- GPU履歴は互換な完了済み領域を再利用する。実行中の数を固定の二重バッファで仮定しない。
- セッション管理領域とネイティブ確保より前に容量を予約する。CPUの利用者が生成する候補はWriteの前に存在するため、その確保や副作用を事前に制限する保証はない。Writeの所有数検査に失敗した候補の所有権は呼び出し側に残る。公開中、候補、借用中、隔離中、解放再試行中の所有者を全て計上する。
- 受付時に分かる予算不足は部品開始前に拒否し、動的なWriteの予算不足は実行の失敗として扱う。継続状態を捨てたり隠れたGPU待ちを挿入したりしない。

GPU領域の`maxVersions`と同時実行上限は別の制約である。既定はそれぞれ3世代と2送信とし、正の値だけを許可する。実際の記述子と依存により必要領域が増える場合も予算内に限定する。

### 公開APIと契約の差分

以下は基準コミットに対する追加提案の抜粋である。既存の`CreateInstance`、`ExecuteAsync`、`RecordAsync`、手動送信APIは削除しない。セッションを使わない経路へ新しい保持保証を付けない。

```diff
+namespace Lumyte.Pipelines
+{
+    public readonly struct PipelineStateSlot<T> { }
+    public sealed class PipelineStateLayout { }
+    public sealed class PipelineStateLayoutBuilder
+    {
+        // 同名、Build後の追加を拒否する。releaseは専有値だけに指定する。
+        public PipelineStateSlot<T> State<T>(string name, T initial,
+            Func<T, ValueTask>? release = null);
+        public PipelineStateLayout Build();
+    }
+    public sealed record PipelineSessionOptions
+    {
+        // いずれも正数。超過は候補作成前に拒否する。
+        public int MaxPendingRuns { get; init; } = 2;
+        public int MaxOwnedValues { get; init; } = 1024;
+    }
+    public sealed class PipelineStateContext
+    {
+        // 開始時の値。外部レイアウト、終了済み実行を拒否する。
+        public T Read<T>(PipelineStateSlot<T> slot);
+        // 一スロット一更新。候補だけを書き、終了後の呼出しを拒否する。
+        public void Write<T>(PipelineStateSlot<T> slot, T candidate);
+    }
+    public readonly record struct PipelineStateInput<T>(T Input, PipelineStateContext State);
+}
+namespace Lumyte.Pipelines.Execution
+{
+    public sealed class PipelineSession : IAsyncDisposable
+    {
+        public PipelineSession(PipelineStateLayout layout, PipelineSessionOptions options);
+        // bindingを借用する。内部で一回実行を作り、終了後に解放する。
+        public ValueTask<TOutput> ExecuteAsync<TInput, TOutput>(
+            CpuTemplateBinding<PipelineStateInput<TInput>, TOutput> binding,
+            TInput input, CancellationToken cancellationToken = default);
+        public ValueTask ResetAsync(CancellationToken cancellationToken = default);
+        // 受付を閉じ、実使用と解放を待つ。失敗分だけ再試行可能。
+        public ValueTask DisposeAsync();
+    }
+}
+namespace Lumyte.Graphics.Pipelines
+{
+    public readonly struct GraphicsHistoryTextureSlot { }
+    public sealed class GraphicsSessionLayout { }
+    public sealed class GraphicsSessionLayoutBuilder
+    {
+        // 記述子を凍結する。世代数は正数。Build後の追加を拒否する。
+        public GraphicsHistoryTextureSlot HistoryTexture(string name,
+            TextureDesc description, int maxVersions = 3);
+        public GraphicsSessionLayout Build();
+    }
+    public sealed record GraphicsPipelineSessionOptions
+    {
+        public int MaxInFlightSubmissions { get; init; } = 2;
+        public long MaxResidentBytes { get; init; } = 268435456;
+    }
+    public readonly struct GraphicsHistoryTexture
+    {
+        public bool HasValue { get; }
+        // HasValueがfalseならTexture取得はInvalidOperationException。
+        public IGraphicsTexture Texture { get; }
+        public TextureState State { get; }
+        public BarrierScope Scope { get; }
+    }
+    public sealed class GraphicsStateContext
+    {
+        public GraphicsHistoryTexture Read(GraphicsHistoryTextureSlot slot);
+        // 実行に属する出力。同じslotの再取得は同じ領域を返す。
+        public GraphicsHistoryTexture WriteTarget(GraphicsHistoryTextureSlot slot);
+    }
+    public readonly record struct GraphicsStateInput<T>(T Input, GraphicsStateContext State);
+    public sealed class GraphicsPipelineSession : IAsyncDisposable
+    {
+        public GraphicsPipelineSession(IGraphicDevice device,
+            GraphicsSessionLayout layout, GraphicsPipelineSessionOptions options);
+        // 送信と公開までを返す。GPU完了待ちではない。
+        public ValueTask SubmitAsync<TFrame, TOutput>(
+            GraphicsPipelineTemplate<GraphicsStateInput<TFrame>, TOutput> template,
+            TFrame frame, CancellationToken cancellationToken = default);
+        // 受付済み送信の完了を確認する。取消は待機だけを中止する。
+        public ValueTask DrainAsync(CancellationToken cancellationToken = default);
+        public ValueTask ResetAsync(CancellationToken cancellationToken = default);
+        public ValueTask DisposeAsync();
+    }
+}
```

差分中のGraphics資源型は`Lumyte.Graphics.Abstractions`を参照する。セッションはテンプレートの定義を受付時に保持する。テンプレートを閉じても受付済みの記録を無効化しない。

### 受け入れ条件

実装を評価する際は以下の振る舞いを確認する。性能の改善は測定するまで確定しない。

- 同じ定義の二つのセッションが混ざらず、同一セッションの二回実行が受付順に状態を引き継ぐ。
- 複数スロットの途中失敗、取消と公開の競合、条件分岐の未選択経路で部分公開しない。
- 別レイアウト、終了済みcontext、二重更新、同じ専有実体の二重移譲を拒否する。
- 初期値、更新なし、リセット、容量不足、確保失敗、解放の一回失敗と再試行で所有数と予約数が一致する。
- GPUで初回の履歴なし、二回目の読取り、複数送信、サイズ変更、デバイス喪失を確認する。Aへの書込み、Aの読取りだけの送信、Aの再利用という三送信で、最後の読取りが終わるまでAを再利用しないことと、初期状態の更新を確認する。
- 更新producerのカリング、記録失敗、未送信、送信結果不明、送信後取消で誤公開や早期解放がない。
- 描画結果を一時資源だけの経路と比較し、バリアと最終状態が保持後も正しいことを実GPUで確認する。
- CPUのスロット総数と変更数を独立に増やし、変更なしの定常実行で保持機能による全量コピーと全件走査がないことを確認する。
- 同じ仕事量で保持なし、外部手動保持、セッション保持を比較する。準備時間、公開時間、割当て量、常駐容量、GPU待ち、転送量を区別する。
- GPU履歴は同じ入力、解像度、backend、同時送信数で比較する。通常経路にCPUのフレームごとのGPU待ちがないことと、領域再利用時の安全性を別々に確認する。

## 検討した代替案

- テンプレートへ可変状態を保存する案は引数を減らせるが、別セッションと並行実行の値が混ざる。不変定義と所有者を分離する。
- 全てを外部入力と所有者で渡す案は既存APIを保てるが、一括公開、退役、容量管理が各利用者へ重複する。手動経路として残し、管理対象にはセッションを使う。
- 毎回全状態を複製する案は独立性を説明しやすいが、大きなCPU配列とGPU画像のコピーを増やす。不変値の共有と変更索引を使う。
- GPU実完了まで全更新を直列化する案は失敗の境界が単純だが、CPU準備とGPU処理の重なりを失う。Graphicsだけに依存付き公開を設ける。
- 任意の状態を直接変更する案はコピーを省けるが、失敗した実行から以前の内容へ戻せない。候補の別領域と完了済み領域の再利用を使う。

## 結果と影響

利用者は状態とその所有者を宣言し、実行間の更新と後始末をセッションへ任せられる。代わりに不変値の扱い、専有値の移譲、容量の指定、外部副作用の管理が必要になる。継続状態、キャッシュ、再利用資源を同じ所有基盤で扱うが、内容の意味は統一しない。

Graphicsでは手動送信と管理対象送信を明確に分ける。セッションの管理対象を外部から書き換える使い方や、異なるキューの同期は対象外とする。既存の手動APIと一回実行の保証は維持する。

状態管理が追加する処理は差分更新と領域再利用で抑える。ただし全体の速度向上や割当てゼロは保証しない。機能の正しさ、APIの型整合性、実GPUの同期、性能はそれぞれ独立して検証する。
