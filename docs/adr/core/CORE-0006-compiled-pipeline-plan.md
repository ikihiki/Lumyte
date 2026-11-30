# ADR-CORE-0006: 実入力から独立した型付きコンパイル結果を定める

- 状態: 採用
- 日付: 2026-11-30
- 基準コミット: `fcde70b3c84a620ab776ca19982ff678fe142315`

## 背景

CPU処理の作者は、構築方法に依存しない検証済みの結果を保存し、新しい入力で評価したい。基準コミットには一般Pipelineの実装がなく、関数の接続だけでは型付きの依存順・要求上限・回収を共通化できない。

## 決定

PipelineBuildHost.Buildは実入力を含まない不変のCompiledPipelinePlanを返す。これは検証済みの型付きプログラムであり、呼出しごとの入力と評価結果とは別の寿命を持つ。特殊なサービスを必要としないCPU処理にも同じ結果形式を使う。

### 利用者の変更前・変更後

変更前は同じ整数変換を関数で呼ぶ。変更後は作者Stageをコンパイルし、新しい入力を別の呼出しに束縛する。incrementは入力へ1を加えるIStage<IPipelineContext, int, int>、contextsは空のIPipelineContextを貸すfactoryとする。

~~~csharp
// 変更前: アプリの関数。
int output = input + 1;
~~~

~~~csharp
using Lumyte.Pipelines;

var g = new PipelineGraph<IPipelineContext, int>();
using var host = new PipelineBuildHost(new PipelineBudget(8, 4096, 2, 1));
using CompiledPipelinePlan<IPipelineContext, int, int> plan =
    host.Build(g.Complete(g.Input.Then(increment)));
using PipelineResult<int> first = await plan.PrepareAsync(contexts, 10, ct);
using PipelineResult<int> second = await plan.PrepareAsync(contexts, 20, ct);
int a = first.Value;  // 11
int b = second.Value; // 21。firstの入力・scope・leaseを再利用しない。
~~~

正常時の解放を示す。取消し・例外時にも開始済みの処理をdrainしてからcontextとownerを返し、cleanup失敗はRetireAsyncで再試行する。生存中の結果を持つplanとhostのDisposeは拒否する。

### 結果に固定する情報

コンパイラーはrootからoutputまでの閉じた有向非循環グラフを検証し、読み取り専用の結果へ固定する。

- **型と所属**: 入力root、各出力slot、node identity、型付きproducer edge、分岐と合流、トポロジカル順序を保持する。edgeは発行元planと世代を含み、Indexだけで同一視しない。公開constructorのないedgeもdefault・foreignを検証する。
- **作者の値**: visitorで受け取ったexact factoryと不変captureを保持する。1〜6入力の順番を保存し、DescribeとCreateに同じfactoryを使う。processorは再入可能で、呼出し状態を可変fieldへ保存しない。
- **検証**: 不正な出力、未定義producer、循環、異なるbuilderのport、型・context能力不足、変更済み定義、非有限上限をBuildで拒否する。Completeはbuilderをsealし、その後の追加・二回Completeを拒否する。外部実装のdefinitionも信頼せず全edgeを検証して取り込む。
- **要件**: 各nodeのStageInputDescriptions、StageRequirements、schema identity/version、layoutとextentの一般的な記述、OutputMaxElements、checked保持量を固定する。拡張要件は不変で有限とし、型付きconsumerが解釈できない要件は受入れ時に拒否する。Coreはbackendクラス名による分類をしない。
- **実入力との分離**: Buildは入力値を読み込まない。schemaなし入力にはMaxInputElementsを要求し、各呼出しのadmissionで実個数と全opaque子を最初のprocessor前に検査する。各出力もactual <= compiledを公開前に照合する。
- **遅延値**: 評価値はprogramに格納しない。非同期I/OをawaitするCPU Stageも、producerがdata-readyになってから実行できる。Coreは特定サービスの完了を推測せず、必要能力を明示したfactoryとbindingを使う。新しいscheduler、暗黙のTask.Run、ThreadPool配送は導入しない。

### 公開consumerの境界

別assemblyのconsumerはInputEdgeとOutputEdgeを入口に、Visitからcaptured factoryとtyped edgeを受け取り、DescribeNodeでコンパイル済み要件を取得できる。NodeOfはそのplanの出力edgeだけを受け、rootにはnodeがない。visitor順はトポロジカル順とし、forkの共有producerを一度だけ通知する。Visitはprocessorを起動せず、閉じた構造を追加・書換えない。

別consumerへの射影はこの公開境界を使う。プログラム自体は特定consumerの所有scopeを持たず、consumerが独立に所属・authority・有限予算を検証する。opaque値の許可は正確なbinding authorityと再帰bundle契約によって決まり、型名のreflectionやサービス探索では決めない。

### 契約と API 差分

基準実装に存在しない追加宣言である。一般のStage、graph、typed visitorと予算を用い、Buildの戻り値を一つの具象結果へ固定する。IPipelineという別名の結果interfaceは追加しない。

~~~diff
 namespace Lumyte.Pipelines
 {
+    public sealed class PipelineBuildHost : IDisposable
+    {
+        public PipelineBuildHost(PipelineBudget budget);
+        // 独自入力のschema/layoutを型付きで指定。未指定は組込scalarだけ。
+        public CompiledPipelinePlan<TContext, A, O> Build<TContext, A, O>(
+            IPipelineDefinition<TContext, A, O> definition,
+            PipelineValueDescription inputDescription) where TContext : class;
+        // definitionを検証・freezeし、Describe上限とprocessorを生成する。実入力は別引数。
+        public CompiledPipelinePlan<TContext, A, O> Build<TContext, A, O>(
+            IPipelineDefinition<TContext, A, O> definition) where TContext : class;
+        public ValueTask RetireAsync(); // drain後、未完了cleanupだけ再試行。
+        public void Dispose(); // 使用中・cleanup未完了は拒否。
+    }
+    public sealed class CompiledPipelinePlan<TContext, A, O> : IDisposable where TContext : class
+    {
+        public PipelineEdge<A> InputEdge { get; }
+        public PipelineEdge<O> OutputEdge { get; }
+        public int NodeCount { get; }
+        public void Visit(IPipelineDefinitionVisitor<TContext> visitor);
+        public PipelineNodeIdentity NodeOf<T>(PipelineEdge<T> output);
+        public CompiledStageDescription DescribeNode(PipelineNodeIdentity node);
+        // 入力data-readyに従って評価。bindingをdrain・回収まで保持する。
+        // 外部サービスの完了依存も作者processorが明示してawaitできる。
+        public ValueTask<PipelineResult<O>> PrepareAsync(IPipelineContextFactory<TContext> contexts,
+            A input, CancellationToken cancellationToken = default);
+        public ValueTask RetireAsync();
+        public void Dispose();
+    }
+    // plan発行。不正・foreign・stale identityをDescribeNodeで拒否。
+    public readonly struct PipelineNodeIdentity;
+    public sealed class CompiledStageDescription
+    {
+        public StageInputDescriptions Inputs { get; }
+        public StageRequirements Requirements { get; }
+    }
+    public sealed class PipelineResult<T> : IDisposable
+    {
+        // 有効な結果scopeのCPU可読値だけ。opaqueはauthorityの宣言viewを使う。
+        public T Value { get; }
+        public ValueLease<T> Lease { get; }
+        public ValueTask RetireAsync(); // 未完了ownerを保持して再試行可能。
+        public void Dispose(); // 未完了cleanup・使用中は拒否。暗黙waitなし。
+    }
 }
~~~

StageRequirements.OutputMaxElementsの既定値0は空出力だけを許す。scalar作者も1を指定し、動的metadataは有限の上限を指定する。組込scalarのroot記述は型と有限固定サイズから作る。独自入力はBuildのinputDescriptionへschema/layoutを指定する。schemaなしmetadataも有限layout記述とIImmutablePipelineInput、MaxInputElementsを要求する。空文字列によるschema省略はscalar以外では拒否し、任意objectを入出力の型消去表現として使わない。

## 検討した代替案

- 定義interfaceをコンパイル結果と呼ぶだけにする: 記述量は少ないが、検証済みproducer・順序・要求上限をconsumerへ渡せない。
- 毎回の入力と不変programを同一objectへ保存する: 呼出しは短いが、同時評価と新入力の所属が混ざる。入力はPrepareAsyncの独立引数とする。

## 結果と影響

構築方法と実行サービスから独立した結果を先に確定できる。consumerは公開visitorと要件記述で閉じたprogramを読み、評価は毎回新しいrunで進む。

- **受入条件**: 同じprogramを異なるCPU入力へ適用し、入力と結果leaseを混ぜない。fork/join、1〜6入力、foreign edge、循環、上限超過、freeze後変更、cross-run lease、await失敗時の全drainとcleanup再試行を確認する。
- **検証範囲**: 型付きの参照モデルのコンパイルは公開形状の検査に限る。完全なDAG実装、全サービスの統合や実行時の成立を文書だけで認定しない。
