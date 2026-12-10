# ADR-CORE-0014: 実行間の状態をセッションで保持し差分更新する

- 状態: 採用
- 日付: 2026-12-07
- 基準コミット: `bfcf82df353119d83de2d5597a3309f8481e103f`
- 変更関係: 一部変更
- 変更元: [CORE-0010の決定](CORE-0010-cpu-pipeline-execution-builder.md#決定)、[GRAPHICS-0074の決定](../graphics/GRAPHICS-0074-contract-based-graphics-pipelines.md#決定)
- 変更対象: CPUの実行間状態とGraphicsの全自動管理資産の持ち越し、呼び出し側によるGPU使用期間の管理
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

状態の所有者としてセッションを追加し、定義、セッション、各実行を分離する。状態は型付きのスロットで宣言し、実行は公開済み世代を借用して変更分だけを候補へ書く。CPUの更新は成功時に一括公開し、Graphicsは自動管理する資産全般を再利用し、GPU使用期間と次回実行の直列化は呼び出し側が保証する。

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

### CPUの成功、取消、公開の順序

CPUでは同じセッションの更新実行を受付順に直列化する。別セッションは独立して進行し、共有した利用者サービスのスレッド安全性までは保証しない。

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

CPUのキャッシュと再利用資源には継続状態と同じ容量、世代、退役台帳を使う。キャッシュのキー、互換性判定、再利用資源の初期化は作者が指定する。単なる型一致を内容の互換性と見なさない。

この判断では低水準の公開APIを増やさず、キャッシュとプールの作者は不変の索引を`State`として保持する。破棄可能な項目の追い出しは次の索引候補を作り、索引内の子所有者は外部の共有所有者が保持し、索引値から暗黙に再帰解放しない。子の参照数、容量、退役はその共有所有者の責務とする。セッションが自動管理する単位は各スロットへ移譲した値だけである。GPU資源は次節の専用経路を使い、通常の管理対象値に隠して更新しない。

### Graphicsの持ち越しと呼び出し側の同期

Graphicsセッションはパイプラインが自動管理する資産の所有者とする。履歴画像だけを特別扱いせず、次回も必要な資産を互換性が続く間は全て引き継ぐ。GPU実行中かどうかの監視、送信、待機、実行の自動直列化は追加しない。

同じセッションで作った命令をGPUが実行中であれば、そのセッションのパイプラインを再実行してはならない。呼び出し側は命令の全使用が終わった後に、再記録、リセット、破棄を行う。セッションが異なっても同じ外部資源を共有する場合の同期は呼び出し側の責務である。

この前提は履歴画像だけでなく、テーブル、Upload領域、準備済み状態にも適用する。未送信でも記録済み命令が後から実行され得る間は、同じ保持資産を書き換えない。命令の再送信も全て終わった後に次の記録へ進む。

実行の経路は以下のとおりである。

```text
不変テンプレートと状態宣言 → セッションの保持資産を照合
  → 入力投影とInvoke → 全体のCompile → 必要な準備とRecordAsync
  → 呼び出し側のFinish、Submit、実完了の確認
  → 次回のRecordAsyncで同じ保持資産を再利用
```

以下は提案する記録APIと既存の手動送信APIを組み合わせる例である。`device`、`description`、`template`の構築は省略する。テンプレートは履歴を読まず描画先を全上書きする例とし、履歴ありの場合は後述の入力契約を使う。

```csharp
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

var states = new GraphicsSessionLayoutBuilder();
GraphicsHistoryTextureSlot history = states.HistoryTexture("history", description);
await using var session = new GraphicsPipelineSession(device, states.Build(), new());
// templateの型はGraphicsPipelineTemplate<GraphicsStateInput<float>, int>。
using (IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new()))
{
    await session.RecordAsync(template, 0.5f, commands);
    commands.Finish();
    using IGraphicsSubmission submission = device.Queue.Submit([commands]);
    await submission.WaitAsync(); // 呼び出し側が実完了を確認する。
}
// この後にのみ次のRecordAsync、ResetAsync、DisposeAsyncを行う。
```

記録成功後の資源状態は、その命令がその順序で実行されることを前提とする。命令を破棄した場合、送信結果が不明な場合、GPU実行が失敗した場合は、呼び出し側が安全な使用終了を保証してから`ResetAsync`する。セッション自身が送信の成否を推測したり、待機を開始したりしない。

### 自動管理資産の全体と保持条件

基準コミットの生成元から、保持対象を以下のように分類する。資産の再利用と、その内容が次回の正しい結果であることは別に判定する。

- `CompiledGraphicsPipeline`の割当て群は、内部画像、生バッファ、シェーダーデータバッファ、Upload用の対応資源を含む。記述子、容量、型、メモリー配置、ABIが互換なら実体を引き継ぐ。一時資源の内容は未定義として扱い、必要な再初期化と転送を省略しない。
- 同型のビューとサンプラーは実体と正規化した記述子で照合する。`CompiledGraphicsPipeline.CreateView`のビューと`PipelineShaderResourceOwner.Sampler`のサンプラーを、各実行の破棄ではなくセッションの破棄まで保持する。
- `PipelineShaderResourceOwner`が持つ`ArgumentTablePlan`、実体の`IArgumentTable`、登録集合、分割結果、参照解決とbackendのbinding情報を引き継ぐ。テーブルだけ残し、参照先資源や対応するABIを失う扱いをしない。
- シェーダー引数の転送先領域とネイティブ固定参照は、参照先の実体と版、範囲、アクセス、ABIが一致する部分を引き継ぐ。実行に属する参照ラッパーとパッキング結果は今回の入力へ再束縛して生成し、古いinvocationを捕捉した値を保存しない。
- テンプレート部品の準備が所有するシェーダー、描画用または計算用のネイティブpipeline、その他の準備済み所有者も対象とする。`GraphicsPipelineTemplateInstance.Own`に集める所有者は、部品と依存入力が互換ならセッションへ帰属を移す。
- テンプレートの解析済み構造と資産の互換性キーを引き継ぐ。実行ごとのbuilder、コンパイル済み計画、binding索引、登録要求、作業配列、入力、論理ハンドル、終了通知、取消状態、記録済みフラグは作り直す。再利用したネイティブ資産へ今回の実行の対応を作り、管理対象の全実行状態まで保持したとは扱わない。
- 外部入力、外部所有者と`Retain`で借用する寿命は所有権を奪わない。実体の同一性を再検査する。呼び出し側はGPU使用終了だけでなく、セッションがその入力のビューとテーブル登録を保持する期間も入力を生かす。差替え後のRecordAsyncが成功して旧参照の解放が完了するか、ResetAsyncまたはDisposeAsyncが成功するまで旧入力を破棄しない。

`GraphicsPipelineTemplateInstance.cs`の`Own`と`GraphicsTemplatePreparationContext.cs`の`Own`は、任意の`IDisposable`の意味を解析する機構ではない。既存の部品作者APIを維持しつつ、セッション用の内部準備台帳へ部品単位で所有者を移す。準備の互換性と再束縛の宣言がない部品では、入力が同じでも準備を再実行する。標準の自動管理資産を持つ全ての部品は次の内部契約へ移し、既存の任意の外部IDisposableを保持するだけで再利用可能とは扱わない。

資産キーにはセッション、テンプレート定義、挿入箇所、部品、資源の定義識別と記述子を含める。キーに毎回新しい実行識別子を入れない。同じテンプレートを二か所へ挿入しても可変資産を誤って共有せず、同じ呼出し箇所の次回実行では一致するようにする。

履歴は内容も引き継ぐため、`Read(history)`と`WriteTarget(history)`を区別する。前回を読みながら次の画像を生成する場合だけ二つの領域を使い、GPU同時実行の世代管理として領域を増やさない。初回の`Read`は`HasValue == false`であり、初回用テンプレートには不在画像の必須ネイティブフィールドを置かない。

### 準備の再利用と実行への再束縛

セッション向けの準備は、不変の生成レシピ、保持資産、毎回の束縛結果を分離する。標準部品のレシピは実体の生成依存と内容の更新依存を列挙し、互換性キーを作る。キーは入力オブジェクトの参照一致だけにせず、宣言した値の版、資産の版、ABIと記述子を含める。

内部の資産台帳は生成前の容量予約、所有権移譲、依存による無効化、解放失敗の再試行を担当する。生成に失敗した部分所有者も即時に登録し、取り出せない所有者を作らない。ビューとArgumentTableの参照先もこの依存辺へ登録する。

準備の二段階を維持する。ネイティブ資産の段階では互換なシェーダー、pipeline、領域を取得し、参照確定後の段階では今回の参照を使って束縛結果を新しく作る。以前のinvocationを捕捉したShaderResources、IGpuRef、パスハンドル、contextをそのまま次回へ返さない。

例えばシェーダーと描画形式が同じで引数値だけが変わった場合、ネイティブpipelineは同じまま、引数の内容と今回の参照束縛を更新する。テーブル分割が変われば参照番号とそのパッキングを無効化するが、シェーダーと描画形式が変わらなければネイティブpipelineまで再生成しない。

セッション経路では実行オブジェクトのDisposeが借用資産を解放せず、実行の束縛結果だけを閉じる。セッション自身が資産を解放する経路ではGPU状態を照会しない。既存の単独利用経路のcommand-buffer状態検査と所有権は変更しない。

GraphicsのCPU側のRecordAsync、ResetAsync、DisposeAsyncも互いに並行して呼んではならない。これも呼び出し側の事前条件とし、セッションの受付キューや待機を設けない。

### ArgumentTableと参照の再利用

ArgumentTableは登録と参照解決を含む単位で保持する。基準コードの`ArgumentTablePlan.MaterializeResources`は収集後の一回の実体化を前提とするため、その同じメソッドを再び呼ぶだけでは再利用にならない。セッション用の内部更新経路を追加し、公開済みの登録所有者を不正に再収集状態へ戻さない。

更新時の条件は以下のとおりである。

- 登録内容、順序、実体、範囲、アクセス、カラー出力数、描画または計算の種類、ABI、デバイスが同じならテーブルと参照番号を再利用する。内容が不変でも各実行の資源契約との照合は行う。
- 入力値だけの変更はテーブルを再生成せず、必要な引数データと今回の実行の参照ラッパーだけを更新する。画像またはバッファの差替えでは該当登録と参照解決結果を無効化する。
- backendが安全に更新できる登録は差分更新し、登録の削除、容量、分割、レイアウトの変更で更新できない場合は影響するテーブル群を再構築する。
- 全登録がbindingに現れる既存規則、添付画像とsampled画像の別名による分割、backendの上限を維持する。未到達の引数だからという理由で安全検査を省略しない。
- 参照番号やGPU addressが変わったら、それを含むパッキング結果、参照閉包、Upload内容、ネイティブbindingを依存順に更新する。古い実行の公開ハンドルを新しい所有者として受け入れない。

資産を参照する所有者の辺を台帳で保持し、同じ資産を二重解放しない。無効化では依存側から解放し、新しい準備は依存先から行う。上位のテーブルが残ったまま参照先だけを交換して、古い参照を有効と扱うことを禁止する。

途中失敗で変更した資産は再利用可能として公開しない。CPUの継続状態は従来どおり部分公開を避けるが、GPU準備キャッシュは失敗時に内容を巻き戻すための全量複製を行わない。影響した部分を無効とし、呼び出し側が記録途中の命令を破棄した後に再準備できるようにする。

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
// commandsは呼び出し側が作成した記録中のコマンドバッファ。
await session.RecordAsync(clearTemplate, 0.5f, commands);
// Finish、Submit、実完了の確認は前の例と同じ順で行う。

sealed record HistoryPayload(GraphicsResourceValue<IGraphicsTexture> Image);
```

`WriteTarget`は入力投影より前に予約済みの領域を返すだけであり、取得関数から新しく確保しない。履歴ありの部品では別のネイティブフィールドへ`Read(history)`の画像と状態を投影し、Readアクセスと書込み先を同じ契約へ宣言する。履歴なしのテンプレートにはそのフィールドを置かない。

セッションは成功した記録の予測最終状態をGetFinalTextureStateとGetFinalScopeから保持する。これは命令が実行された証拠ではなく、次回呼出しの事前条件によって初めて次の初期状態として使える。読取りだけの資源も更新対象とし、次回はその状態を初期状態へ投影する。外部から状態を変更した場合は呼び出し側がリセットし、古い状態を使わない。

サイズ、形式、デバイス、ABIの変更では互換性を再検査する。履歴記述子の変更には新しいレイアウトとセッションを使う。`ResetAsync`は履歴の内容を空にし、状態と参照の対応を再初期化する。命令破棄や実行失敗からの回復では、ResetAsyncが影響した内部画像と状態不明の参照先を再生成する。生き残った画像の状態を初期状態へ書き換えるだけの回復はしない。状態不明の外部入力は所有者が再生成または既知状態へ遷移させてから再入力する。デバイス喪失後に古いネイティブ資産を再利用しない。

記録失敗はコマンドバッファを巻き戻さない。呼び出し側は当該バッファ全体を破棄するため、他の仕事を混在させる場合もその仕事を再記録する。失敗前の既知状態の控えは保持するが、途中の予測遷移を確定状態にせず、次回までにResetAsyncで回復する。

以下は未送信の記録を破棄する場合の提案API例である。`commands`の生成と記録は省略する。

```csharp
// commandsに記録済みだが、送信しないと決めた場合。
commands.Dispose(); // 後からこの命令を実行しない。
await session.ResetAsync(); // 履歴を空にし、状態不明の内部資源を再生成する。
// 次回は初回用テンプレートを使う。
```

送信結果が不明な場合はこの例のように直ちにResetAsyncせず、呼び出し側が全使用終了を確認する。確認不能なら再実行と破棄を行わず、デバイス終了など安全な回復の境界を所有者が確立する。

### 速度とメモリーの契約

保持のための全量コピーを追加しない。各実行のInvokeとCompileは従来どおり行い、ネイティブ資産の再生成を減らす。管理対象のグラフ構築と割当てが全てなくなる保証はしない。スロット番号と型検査情報を定義時に解析し、実行では番号による配列参照と変更索引を使う。任意の部品本体から更新先を推測せず、Write時に変更索引へ追加する。

速度と容量の条件は以下のとおりである。

- 継続状態の内容を自動コピーしない。変更のない所有者と不変値は世代間で共有する。
- 公開処理は変更スロット数に比例させる。診断を無効にした通常実行で、全スロットの列挙や文字列辞書の構築を追加しない。
- CPUの変更索引とGraphicsのネイティブ領域を容量内で再利用する。既存の一回実行が持つ割当てと、状態管理が追加する割当ては分けて評価する。
- GPU資産は呼び出し側が全使用終了を保証した領域を再利用する。自動的な実行中世代の追跡や完了確認を追加しない。
- セッション管理領域とネイティブ確保より前に容量を予約する。CPUの利用者が生成する候補はWriteの前に存在するため、その確保や副作用を事前に制限する保証はない。Writeの所有数検査に失敗した候補の所有権は呼び出し側に残る。公開中、候補、借用中、解放再試行中の所有者を全て計上する。
- 受付時に分かる予算不足は部品開始前に拒否し、動的なWriteの予算不足は実行の失敗として扱う。継続状態を捨てたり隠れたGPU待ちを挿入したりしない。

GraphicsのMaxResidentBytesはセッションの生成経路で容量を宣言した内部資産を対象とする。生成前に宣言容量と資産ごとの固定管理容量を予約し、共有資産は一度だけ計上する。ネイティブdriverの内部使用量までの厳密な上限ではなく、画像、バッファの宣言容量とテーブルなどの管理予約を制限する。失敗した生成は部分所有者を台帳へ移して解放し、成功した解放の後にだけ予約を返す。外部の任意のOwn(IDisposable)が行う事前確保と内部の子確保はバイト制限の保証外であり、その量は作者が管理する。GPU同時実行数や世代数の設定は追加しない。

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
+        // いずれも正数。超過判明時に拒否。利用者による候補の事前確保は制限しない。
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
+        // 記述子を凍結する。Build後の追加を拒否する。
+        public GraphicsHistoryTextureSlot HistoryTexture(string name,
+            TextureDesc description);
+        public GraphicsSessionLayout Build();
+    }
+    public sealed record GraphicsPipelineSessionOptions
+    {
+        // 容量を宣言して生成する内部資産だけが対象。正数。任意の外部Ownは対象外。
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
+        // 呼び出し側が以前の全命令の使用終了を保証する。自動送信もGPU状態検査もしない。
+        // commandsはRecording。成功は記録終了だけを示し、GPU完了を意味しない。
+        public ValueTask RecordAsync<TFrame, TOutput>(
+            GraphicsPipelineTemplate<GraphicsStateInput<TFrame>, TOutput> template,
+            TFrame frame, IGraphicsCommandBuffer commands,
+            CancellationToken cancellationToken = default);
+        // GPU使用終了、不要な記録済み命令の破棄は呼び出し側の責務。
+        public ValueTask ResetAsync(CancellationToken cancellationToken = default);
+        public ValueTask DisposeAsync();
+    }
+}
```

セッション経路の内部契約も追加する。以下はGraphicsアセンブリ内だけの差分であり、既存の公開ArgumentTablePlanを再収集可能に変えるものではない。

```diff
+namespace Lumyte.Graphics.Pipelines
+{
+    internal sealed class GraphicsSessionAssets
+    {
+        // bytesと資産管理の固定容量を生成前に予約する。
+        // 既存の互換なキーは同じ所有者を返す。
+        internal T Acquire<T>(object key, long bytes, Func<T> create,
+            bool persistent = false) where T : IDisposable;
+        internal void Reserve(long bytes);
+        internal void Return(long bytes);
+        // 今回使った資産を追跡し、未使用資産を依存側から解放する。
+        internal void Begin();
+        internal void Complete();
+        // 成功した解放だけ台帳から除く。失敗分は次回に再試行する。
+        internal void Release();
+    }
+    public sealed partial class GraphicsCpuStageContext
+    {
+        // 標準部品専用。外部の任意のOwnに再利用保証を付けない。
+        // 今回のpayloadは作り直し、ネイティブの不変資産だけを取得する。
+        internal T AcquireNative<T>(object descriptor, long bytes,
+            Func<T> create, Action<T> own) where T : IDisposable;
+    }
+}
+namespace Lumyte.Graphics.Abstractions
+{
+    // Graphicsアセンブリ間で内部共有し、公開APIにはしない。
+    internal sealed class ArgumentTableSessionCache : IDisposable
+    {
+        internal ArgumentPartition Acquire(int index, object compatibility,
+            ArgumentPartition candidate, IGraphicDevice device, CancellationToken token);
+        internal void Begin();
+        internal void Complete();
+        public void Dispose();
+    }
+}
```

標準部品のAcquireNativeは今回の準備contextに接続し、不変資産を取得して新しいpayloadへ渡す。参照確定後の処理は今回の論理ハンドルと参照を再束縛する。標準ImageEffectsのシェーダーとネイティブpipelineはこの経路を使い、外部から渡された資産は借用のままとする。

部分登録に失敗したテーブルは、実体作成より前に台帳へ登録して解放可能にする。準備の失敗ではセッションを要リセット状態にし、部分的な結果を次回の正しい状態として使わない。解放失敗は台帳に残し、再度のDisposeAsyncで未解放分だけを再試行する。

差分中のGraphics資源型は`Lumyte.Graphics.Abstractions`を参照する。セッションはテンプレートの定義を受付時に保持する。テンプレートを閉じても開始済みの記録を無効化しない。GraphicsのDisposeAsyncはGPUを待たず、呼び出し側の使用終了保証を前提に資産を解放する。

### 受け入れ条件

実装を評価する際は以下の振る舞いを確認する。性能の改善は測定するまで確定しない。

- 同じ定義の二つのセッションが混ざらず、同一セッションの二回実行が受付順に状態を引き継ぐ。
- 複数スロットの途中失敗、取消と公開の競合、条件分岐の未選択経路で部分公開しない。
- 別レイアウト、終了済みcontext、二重更新、同じ専有実体の二重移譲を拒否する。
- 初期値、更新なし、リセット、容量不足、確保失敗、解放の一回失敗と再試行で所有数と予約数が一致する。
- Graphicsの同一入力二回実行で、内部画像、バッファ、Upload領域、ビュー、サンプラー、ArgumentTable、参照と準備所有者の実体再利用を確認する。
- ArgumentTableの登録不変、単独差替え、範囲とアクセス変更、登録削除、分割変更、ABI変更で必要な依存だけが更新されることを確認する。
- 部品の準備が作るシェーダーとネイティブpipelineも棚卸しに含め、保持資産の生成と解放の対応を確認する。
- 履歴の初回、読取りのみの実行、再書込み、サイズ変更、デバイス喪失、記録失敗とリセットで内容と最終状態を誤って継承しない。
- 自動Submit、GPU状態照会、GPU完了待ち、複数送信の世代台帳がGraphicsの通常経路に追加されないことを確認する。使用中の再実行は呼び出し側の契約違反であり、検出を保証しない。
- 描画結果を保持なしの経路と比較する。命令を実行しない場合、部分記録の破棄、外部状態変更後のリセットも確認する。
- CPUのスロット総数と変更数を独立に増やし、変更なしの定常実行で保持機能による全量コピーと全件走査がないことを確認する。
- 同じ仕事量で保持なし、外部手動保持、セッション保持を比較する。準備時間、公開時間、割当て量、常駐容量、GPU待ち、転送量を区別する。
- Graphicsは同じ入力、解像度、backend、呼び出し側の同期手順で比較する。定常実行でテーブルとネイティブ資産の再生成がなく、変更時だけ必要な更新を行うことを計数する。

## 検討した代替案

- テンプレートへ可変状態を保存する案は引数を減らせるが、別セッションと並行実行の値が混ざる。不変定義と所有者を分離する。
- 全てを外部入力と所有者で渡す案は既存APIを保てるが、一括公開、退役、容量管理が各利用者へ重複する。手動経路として残し、管理対象にはセッションを使う。
- 毎回全状態を複製する案は独立性を説明しやすいが、大きなCPU配列とGPU画像のコピーを増やす。不変値の共有と変更索引を使う。
- セッションが送信とGPU完了を監視する案は誤用を検出しやすいが、呼び出し側の既存同期と役割が重複する。GPU使用中の再実行禁止を利用者の契約とし、システム側の自動制御は設けない。
- 任意の状態を直接変更する案はコピーを省けるが、失敗した実行から以前の内容へ戻せない。候補の別領域と完了済み領域の再利用を使う。

## 結果と影響

利用者は状態とその所有者を宣言し、実行間の更新と後始末をセッションへ任せられる。代わりに不変値の扱い、専有値の移譲、容量の指定、外部副作用の管理が必要になる。継続状態、キャッシュ、再利用資源を同じ所有基盤で扱うが、内容の意味は統一しない。

Graphicsでは送信を既存の呼び出し側に残し、保持と記録をセッションに集約する。GPU使用期間、命令破棄、外部資源の同期とキャッシュされた参照先の延長寿命は利用者が保証する。既存の手動APIと一回実行の保証は維持する。

状態管理が追加する処理は差分更新と領域再利用で抑える。ただし全体の速度向上や割当てゼロは保証しない。機能の正しさ、APIの型整合性、実GPUの同期、性能はそれぞれ独立して検証する。
