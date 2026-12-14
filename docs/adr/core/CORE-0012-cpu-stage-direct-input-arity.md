# ADR-CORE-0012: CPU stageへ10個までの型付き入力を直接渡す

- 状態: 採用
- 日付: 2026-12-03
- 基準コミット: `630ef5157a353644574d5199d295f2a275d18b23`
- 変更関係: 独立した追加
- 変更元: [CORE-0010](CORE-0010-cpu-pipeline-execution-builder.md)のtyped配線とCPU処理の契約
- 変更対象: StageとStageAsyncの直接入力数
- 継続する判断: 型付きsymbol、固定Execution登録、一回実行、templateの独立instance、取消と開始済み仕事のdrain

## 背景

三つ以上のproducerを一つのCPU処理へ合流させる利用者は、基準APIの二入力Stageでは一度TupleやDTOへまとめてから処理へ渡す必要がある。基準のsrc/Core/Lumyte.Pipelines.Execution/CpuPipelineBuilder.csとCpuPipelineTemplateBuilder.csは、一入力・二入力の同期処理と非同期処理を公開している。

内部のCpuGraph.csは入力producerの依存をCpuGraph.Addへ渡し、CpuBinaryNode.csとCpuAsyncBinaryNode.csは型付きslotから引数を順に読む。入力数の拡張はこの機構と既存CpuWorkNodeの実完了通知を保ったまま追加できる。

## 決定

通常・template・subpipelineのCPU builderで、StageとStageAsyncへ1〜10個の型付き入力を直接渡せるようにする。既存の一入力・二入力を維持し、3〜10入力のoverloadをそれぞれ追加する。入力ごとの型を独立に保ち、一回の呼び出しを一つの処理nodeへ対応付ける。

### 利用者の変更前・変更後

以下は同じbuilderに属する`CpuValue<int>`のa・b・cが構築済みの場合の抜粋である。usingはSystem.Threading.TasksとLumyte.Pipelines.Executionとする。runtimeの準備・pump・結果観測・停止とprogramのDisposeは既存契約を継続し、ここでは構築時の配線だけを比較する。

変更前は、二つの入力をまとめる補助stageが必要になる。

~~~csharp
CpuValue<(int A, int B)> pair = builder.Stage("pack", a, b, static (x, y) => (x, y));
CpuValue<int> sum = builder.Stage("sum", pair, c, static (p, z) => p.A + p.B + z);
~~~

変更後は、三つのproducerを処理へ直接接続する。引数の並び順が依存edgeの列挙順で変わることはない。

~~~csharp
CpuValue<int> sum = builder.Stage("sum", a, b, c, static (x, y, z) => x + y + z);
~~~

十入力でも同じ形で書く。次のinput1〜input10は同じbuilderに属する構築済みの`CpuValue<int>`である。

~~~csharp
CpuValue<int> total = builder.Stage(
    "sum-ten", input1, input2, input3, input4, input5,
    input6, input7, input8, input9, input10,
    static (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10) =>
        a1 + a2 + a3 + a4 + a5 + a6 + a7 + a8 + a9 + a10);
CpuValue<int> asynchronous = builder.StageAsync(
    "async-ten", input1, input2, input3, input4, input5,
    input6, input7, input8, input9, input10,
    static (a1, a2, a3, a4, a5, a6, a7, a8, a9, a10, token) =>
    {
        token.ThrowIfCancellationRequested();
        return ValueTask.FromResult(a1 + a2 + a3 + a4 + a5 + a6 + a7 + a8 + a9 + a10);
    });
~~~

### 型・依存・実行の契約

入力数だけを増やし、実行許可・所有・結果の意味は変えない。

- **型と順序**: 各入力は独立したT1〜T10を持ち、異なる値型・参照型を混在できる。同じproducerを複数の引数位置へ渡しても位置ごとの引数を保ち、producerは一度だけ実行する。object配列、DynamicInvoke、reflectionや実行時コード生成で型を失わせない。
- **依存**: 全入力のSuccessと任意のCpuConditionが揃ってから、一つの処理nodeを開始する。同じproducerの同じ条件edgeは重複排除するが、引数位置は消さない。入力producerとbranch判定が同一でも、SuccessとTrue/Falseの条件を混同しない。非選択・失敗・取消をdefaultの成功値へ変換しない。
- **nodeと容量**: 入力をまとめる補助処理やpack stageは挿入しない。直接追加する処理nodeは一つで、edgeは実際の固有依存数、複数前段を待つcontrolはその合流node分としてPipelineBudgetへ事前照合する。既存のtemplate展開時の許可制御は別途その規則で計数する。
- **構築と失敗**: 全入力・conditionの所属、default/閉鎖scope、処理delegateのnullを追加前に検査する。最終引数の検査失敗でも名前・node・edge・容量を部分消費しない。構築中にdelegateを実行しない。
- **非同期と寿命**: StageAsyncのCancellationTokenは処理delegateの最後の引数とする。既存CpuWorkNodeがExecution workflowの実完了を観測し、開始済み処理をdrainする。新しいscheduler、worker、Task bridgeや子のExecuteAsyncを追加しない。managed入力とcaptureは借用で、追加した引数を自動Disposeしない。
- **再利用と境界**: templateのInvokeと登録instanceは全入力・出力slotを対応付け、新しい実行状態を作る。subpipeline内の高入力数stageも子の所属と全内部終端の出口条件を維持する。

### 公開API差分

比較元は冒頭の固定mainである。3〜10入力の各個数について同期・非同期overloadを追加する。以下は三入力と十入力、および各builderの十入力を示す抜粋で、4〜9入力にも同じ規則を適用する。型制約や可変長object引数は追加しない。

~~~diff
 namespace Lumyte.Pipelines.Execution
 {
     public sealed class CpuPipelineBuilder<TInput>
     {
+        public CpuValue<O> Stage<T1, T2, T3, O>(string name,
+            CpuValue<T1> input1, CpuValue<T2> input2, CpuValue<T3> input3,
+            Func<T1, T2, T3, O> operation, CpuCondition condition = default);
+        public CpuValue<O> StageAsync<T1, T2, T3, O>(string name,
+            CpuValue<T1> input1, CpuValue<T2> input2, CpuValue<T3> input3,
+            Func<T1, T2, T3, CancellationToken, ValueTask<O>> operation, CpuCondition condition = default);
+        public CpuValue<O> Stage<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, O>(string name,
+            CpuValue<T1> input1, CpuValue<T2> input2, CpuValue<T3> input3, CpuValue<T4> input4,
+            CpuValue<T5> input5, CpuValue<T6> input6, CpuValue<T7> input7, CpuValue<T8> input8,
+            CpuValue<T9> input9, CpuValue<T10> input10,
+            Func<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, O> operation, CpuCondition condition = default);
+        public CpuValue<O> StageAsync<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, O>(string name,
+            CpuValue<T1> input1, CpuValue<T2> input2, CpuValue<T3> input3, CpuValue<T4> input4,
+            CpuValue<T5> input5, CpuValue<T6> input6, CpuValue<T7> input7, CpuValue<T8> input8,
+            CpuValue<T9> input9, CpuValue<T10> input10,
+            Func<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, CancellationToken, ValueTask<O>> operation,
+            CpuCondition condition = default);
     }
     public sealed class CpuPipelineTemplateBuilder<TInput>
     {
+        public CpuTemplateValue<O> Stage<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, O>(string name,
+            CpuTemplateValue<T1> input1, CpuTemplateValue<T2> input2, CpuTemplateValue<T3> input3,
+            CpuTemplateValue<T4> input4, CpuTemplateValue<T5> input5, CpuTemplateValue<T6> input6,
+            CpuTemplateValue<T7> input7, CpuTemplateValue<T8> input8, CpuTemplateValue<T9> input9,
+            CpuTemplateValue<T10> input10,
+            Func<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, O> operation, CpuCondition condition = default);
+        public CpuTemplateValue<O> StageAsync<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, O>(string name,
+            CpuTemplateValue<T1> input1, CpuTemplateValue<T2> input2, CpuTemplateValue<T3> input3,
+            CpuTemplateValue<T4> input4, CpuTemplateValue<T5> input5, CpuTemplateValue<T6> input6,
+            CpuTemplateValue<T7> input7, CpuTemplateValue<T8> input8, CpuTemplateValue<T9> input9,
+            CpuTemplateValue<T10> input10,
+            Func<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, CancellationToken, ValueTask<O>> operation,
+            CpuCondition condition = default);
     }
+    public sealed class CpuSubPipelineBuilder<TInput>
+    {
+        public CpuValue<O> Stage<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, O>(string name,
+            CpuValue<T1> input1, CpuValue<T2> input2, CpuValue<T3> input3, CpuValue<T4> input4,
+            CpuValue<T5> input5, CpuValue<T6> input6, CpuValue<T7> input7, CpuValue<T8> input8,
+            CpuValue<T9> input9, CpuValue<T10> input10,
+            Func<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, O> operation, CpuCondition condition = default);
+        public CpuValue<O> StageAsync<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, O>(string name,
+            CpuValue<T1> input1, CpuValue<T2> input2, CpuValue<T3> input3, CpuValue<T4> input4,
+            CpuValue<T5> input5, CpuValue<T6> input6, CpuValue<T7> input7, CpuValue<T8> input8,
+            CpuValue<T9> input9, CpuValue<T10> input10,
+            Func<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, CancellationToken, ValueTask<O>> operation,
+            CpuCondition condition = default);
+    }
 }
~~~

CpuSubPipelineBuilderはCPU統合に設ける子の構築scopeであり、この差分は高入力数stageの宣言だけを抜粋している。program/template/subpipelineの入口となる一つの型付きschemaを、十個の独立した入口portへ変更する判断ではない。必要なら入口の値にTupleやDTOを使うことも継続して認める。

## 検討した代替案

- **二入力とTupleの組み立てだけを使う**: APIを小さく保てるが、利用側に補助stageと中間symbolが増え、三つ以上の直接依存を記述しづらい。通常の入力数を十まで直接表現する。
- **object配列や可変長引数へ統一する**: 個数を固定せずに扱えるが、入力の型と引数位置の検査を弱める。各引数の型をC#のgeneric引数として保持する。
- **全引数数のsource generatorを新設する**: 利用時の記述量を減らせるが、十までの固定familyには新しい生成時依存が要らない。通常の型付きC#宣言を用い、実行時のreflectionにも依存しない。

## 結果と影響

利用者は十個までの異なる型のproducerを、一つの同期または非同期CPU処理へ直接渡せる。既存の一入力・二入力コードは変更せず、APIのoverload数と型付き処理nodeの宣言が増える。性能改善を実測値として保証する判断ではない。

受け入れ条件は、3〜10の各入力数を通常・template・subpipelineの同期/非同期で検査し、引数位置・全producer待ち・共有producerの一回実行・条件skip・実async完了・faultと取消の区別を確認することである。最終入力のforeign/defaultやnull処理、容量不足で部分変更が残らず、template再展開と複数instanceでslotと完了状態が混ざらないことを検査する。公開assemblyの十入力利用をReleaseで実行し、strict NativeAOTとtrim publishを確認する。GPU処理やtexture bindingの個数制限を変更する判断は含めない。
