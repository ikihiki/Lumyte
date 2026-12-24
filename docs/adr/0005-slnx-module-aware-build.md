# ADR-0005: モジュールのソリューション定義を使うC#差分ビルド

- 状態: 提案
- 日付: 2026-12-24
- 基準コミット: `bba85ae3f17b615c87f5b3ce130ceff3c6c13bea`
- 変更関係: 一部変更
- 変更元: [ADR-0002](0002-repository-layout.md)の「決定」と「各ディレクトリの役割」、[ADR-0004](0004-build-orchestration.md)の「一つの入口と工程の責務」
- 変更対象: 機能別の配置、モジュール所属の定義、全体ビルドから差分計画への対象選択
- 継続する判断: 正式なプロジェクト名の維持、空プロジェクトを作らない方針、ADRの配置、Falloutの共通入口、言語別workerと権限境界

## 背景

機能の担当者は製品、テスト、サンプル、文書を別々の場所から探す必要がある。依存のない機能の変更でも全体をビルドすると、必要な検証範囲と実際のコンパイル範囲を区別しにくい。モジュール間の参照先を制限しながら、変更の影響と未変更成果物の再利用を同じ依存情報から判断する必要がある。

基準コードの事実は以下のとおりである。ソースへのリンクはすべて基準コミットに固定する。

- [Lumyte.slnx](https://github.com/ikihiki/Lumyte/blob/bba85ae3f17b615c87f5b3ce130ceff3c6c13bea/Lumyte.slnx)は複数カテゴリのプロジェクトを列挙する。
- [build/Build.cs](https://github.com/ikihiki/Lumyte/blob/bba85ae3f17b615c87f5b3ce130ceff3c6c13bea/build/Build.cs)の`Build.CompileAsync`は、指定プロジェクトまたは`BuildSolution`をrestoreしてbuildする。
- [build/Build.Ci.cs](https://github.com/ikihiki/Lumyte/blob/bba85ae3f17b615c87f5b3ce130ceff3c6c13bea/build/Build.Ci.cs)の`Build.BuildSolution`はホスト別のソリューションを生成する。
- [Directory.Build.props](https://github.com/ikihiki/Lumyte/blob/bba85ae3f17b615c87f5b3ce130ceff3c6c13bea/Directory.Build.props)の`RejectPrebuiltProductCompilation`などは、既存成果物を使う検証からの製品コンパイルを禁止する。

## 決定

機能ごとの`.slnx`を所属と公開境界の定義元とし、C#で差分実行計画を作る。実際の参照と入力はMSBuildから取得し、計画と実行を分離する。Falloutの入口と既存workerを維持し、影響のある検証とコンパイルが必要な成果物を別々に選ぶ。

### 利用者の変更前・変更後

変更前は基準コードの`Compile`で全体または一つのプロジェクトを指定する。次の操作は手動でプロジェクトを選ぶため、利用側の検証対象を自動では説明しない。

```sh
dotnet run --project build -c Release -- \
  --target Compile --project src/Core/Lumyte.Signals/Lumyte.Signals.csproj
```

変更後の提案では、差分計画を保存してからコンパイルと既存の名前付き検証を実行する。以下のtargetと引数は追加する契約であり、基準コードには存在しない。

```sh
dotnet run --project build -c Release -- \
  --target PlanAffected --base origin/main

dotnet run --project build -c Release -- \
  --target CompileAffected --plan artifacts/plans/affected.json

dotnet run --project build -c Release -- \
  --target PublishTestCpu --plan artifacts/plans/affected.json --no-build --no-restore

dotnet run --project build -c Release -- \
  --target TestCpu --plan artifacts/plans/affected.json --no-build --no-restore
```

`PlanAffected`は製品をコンパイルしない。SDK、パッケージ、importの評価準備は必要になり得るが、生成物のないことを理由に製品ビルドへ進まない。計画の既定出力は`artifacts/plans/affected.json`とし、保存前に入力を検証する。

計画用の引数と既定値は以下のとおりである。

- `--base`はPlanAffectedの必須引数とする。
- `--head`は既定で`HEAD`とする。
- `--include-working-tree`は既定で無効とし、headが現在のHEADのときだけ許可する。
- `--missing-artifacts`は`BuildMissing`を既定とし、`RequirePrebuilt`も選べる。
- `--configuration`は既存と同じ`Release`を既定とする。`--runtime`未指定はRIDなしの評価とし、必要なpublish構成を計画へ明示する。
- 計画の作成と実行では`--project`、明示的な`--solution`との併用を拒否する。モジュール定義から対象を選び、保存済み計画の構成と異なる実行引数も拒否する。

例えば次の指定は未変更依存のコンパイルを許可しない計画を作る。必要な製品成果物がない場合、CompileAffectedは対象のキーと欠落理由を示して非ゼロで終了する。

```sh
dotnet run --project build -c Release -- \
  --target PlanAffected --base origin/main --head HEAD \
  --missing-artifacts RequirePrebuilt --configuration Release
```

### 配置と所属を一つにする

モジュールは独立して利用・検証できる機能の単位とする。従来のカテゴリをそのまま巨大なモジュールにせず、Signals、Memory、Executionなどは独立性に応じて分ける。

```text
modules/
  signals/
    Signals.slnx
    src/Lumyte.Signals/
    tests/
    benchmarks/
    samples/
    docs/
  audio/
    Audio.slnx
    src/
    tests/
    samples/
    docs/
integration/
  tests/
  samples/
docs/                    # 全体ガイド、サイト、既存ADR
build/                   # 共通のC# runnerとMSBuild連携
tools/                   # 共通ツール
Lumyte.slnx              # モジュール定義から生成する全体ビュー
```

必要なディレクトリだけを作る。共有native資産は当面既存の場所を許容し、入力から利用者への辺を必ず登録する。ADRの識別子と配置は保持する。

所属情報は`.slnx`の`Properties`に格納する。以下は標準のXML構造にLumyte固有の意味を与える提案である。

```xml
<Solution>
  <Properties Name="Lumyte.Module">
    <Property Name="SchemaVersion" Value="1" />
    <Property Name="Id" Value="audio" />
  </Properties>
  <Folder Name="/Source/">
    <Project Path="src/Lumyte.Audio.Abstractions/Lumyte.Audio.Abstractions.csproj">
      <Properties Name="Lumyte.Project">
        <Property Name="Visibility" Value="Public" />
        <Property Name="Role" Value="Contract" />
      </Properties>
    </Project>
    <Project Path="src/Lumyte.Audio/Lumyte.Audio.csproj">
      <Properties Name="Lumyte.Project">
        <Property Name="Visibility" Value="Public" />
        <Property Name="Role" Value="Facade" />
      </Properties>
    </Project>
    <Project Path="src/Lumyte.Audio.OpenAL/Lumyte.Audio.OpenAL.csproj" />
  </Folder>
  <Folder Name="/Tests/">
    <Project Path="tests/Lumyte.Audio.Tests/Lumyte.Audio.Tests.csproj">
      <Properties Name="Lumyte.Project">
        <Property Name="Role" Value="Test" />
      </Properties>
    </Project>
  </Folder>
</Solution>
```

既定は`Role=Library`、`Visibility=Internal`とする。役割には`Library`、`Contract`、`Facade`、`Test`、`Sample`、`Benchmark`、`Tool`を使う。`Visibility=Public`は外部モジュールからの参照許可であり、C#型のアクセス修飾子やNuGet公開可否を変更しない。

定義の読み書きは`Microsoft.VisualStudio.SolutionPersistence`を用いる方針とする。対応するSDK、IDE、ライブラリの版で、独自Propertiesの保存と再読込を検証する。標準ツール自身がLumyteの境界を検査するとは見なさない。

モジュール定義の発見条件は`Lumyte.Module`を持つ`.slnx`とする。プロジェクトの所属は定義への登録で決まり、最寄りのフォルダから推測しない。ID重複、所属重複、未所属の管理対象プロジェクト、不正な役割、未知のLumyte用設定は計画前に失敗させる。

全体ビューはモジュール定義と共通ツールから生成する。`.slnx`の入れ子の取り込みは使わず、ルートのファイルを所属定義として再読込しない。外部の依存プロジェクトもモジュール定義へ重複登録せず、ProjectReferenceから解決する。IDE表示のための補助ビューも生成物として区別する。

### 公開窓口以外への参照を拒否する

同じモジュール内の参照を許可し、モジュール間では公開窓口だけを参照できるようにする。公開窓口は`Public`の`Contract`、`Facade`、または既存の独立した`Library`とする。名前の接尾辞だけで公開扱いにしない。

テストとサンプルは内部実装への参照を許可する。Benchmark、Tool、ホストの構成ルートには自動的な免除を与えず、必要なら参照元・参照先・理由を持つ例外を`.slnx`のLumyte用Propertiesに明示する。例外が不要になった場合も検査で検出する。

例外は参照元Projectの`Lumyte.Project`に記述する。Property名を`AllowInternalReference:<参照先パス>`、Valueを空でない理由とし、パスは所属する`.slnx`からの相対パスとする。以下は構成ルートがバックエンドを選ぶ場合の提案例である。

```xml
<Project Path="src/Lumyte.App.Host/Lumyte.App.Host.csproj">
  <Properties Name="Lumyte.Project">
    <Property
      Name="AllowInternalReference:../../modules/audio/src/Lumyte.Audio.OpenAL/Lumyte.Audio.OpenAL.csproj"
      Value="ホストでOpenAL実装を選択して登録するため" />
  </Properties>
</Project>
```

検査器は参照先を正規化して所属を解決する。実際のProjectReferenceがない、理由が空、対象が不明、または既に公開済みで例外が不要なら失敗する。TestやSampleの自動例外に対する重複指定も拒否する。

例えば、別モジュールの通常のLibraryから`Lumyte.Audio.OpenAL`へ参照すると`CheckBoundaries`は非ゼロで終了する。Audioの公開窓口への参照は許可され、TestからOpenALへの参照は検査を通過する。いずれの参照も差分検出の依存には残す。

集約プロジェクトは選択した実装だけを結ぶ。全バックエンドを自動で集約しない。公開窓口から内部型が公開署名に漏れることもAPI検査の対象にし、参照パスの検査だけで型の隠蔽を保証しない。

### 評価済みの依存を使う

依存の単位はプロジェクトのパスとTFM、RID、Configuration、影響するglobal propertyの組合せとする。例えば同じDocumentation Runnerでも、BrowserとNativeのプロパティが異なれば別の節点になる。

参照の解決は`Microsoft.Build.Graph.ProjectGraph`と評価済み項目を使う。ProjectReference、Analyzer、共有ソース、import、埋め込み資産、実行時資産を記録する。MSBuildのプロジェクトXMLだけを直接読む方法で条件評価を代用しない。

生成器、native、シェーダー、文書のコード取り込みは専用の入力収集処理で補う。製品側の入力はMSBuildの独自Itemかworkerの入力情報として宣言し、モジュールの`.slnx`へ依存一覧を複製しない。暗黙のダウンロードや未宣言の環境入力が残る成果物は再利用不可とする。

例えばMarkdownの一文だけを変えた場合は文書検査を選ぶ。実行可能なコードブロックを取り込むGeneratorがあれば、その文書から生成アセンブリへの辺も辿る。共有Runnerが全例を一つのDLLへ含める間は、そのDLL全体が入力変更の対象になる。

### 差分、影響、必要依存を区別する

PRの差分は対象ブランチとのmerge-baseから指定したheadまでとする。手元では`--include-working-tree`を明示したときだけ、index、未コミット、未追跡ファイルも含める。base側とhead側のグラフを分けて評価し、削除・移動・参照削除も旧所有者と旧利用者から追う。

対象を選ぶ順序は以下のとおりである。

1. 変更ファイルを入力の所有者へ対応付ける。
2. 旧・新グラフの逆方向を辿り、影響する利用者を求める。
3. headに存在する検証と配布対象を選ぶ。
4. 選択した工程に必要な依存を追加する。
5. 成果物キーと利用可能な成果物から、再利用とコンパイルを分ける。

実装変更でも利用側のテストを対象にする。公開APIの差分だけでテストを省略しない。削除済みプロジェクトは実行対象にしないが、残った利用者の参照切れは失敗とする。

共有設定の変更は利用するプロジェクトへ展開する。SDKや共通targetsなどの範囲を特定できなければ全体を再評価する。不明なファイルを無視せず、文書のみなどの分類規則にも該当しない場合は全体検証へ倒す。merge-baseや評価環境が不足する場合は計画を失敗させ、空の成功計画にしない。

例えばテストソースだけの変更では、そのテストをビルドして実行する。製品側に影響を逆流させず、製品DLLは必要依存として再利用する。対象OSで実行できない検証は省略済み成功ではなく、必要な別ワーカーへの割当か未完了として残す。

### 未変更成果物を一致する入力から再利用する

成果物キーはソース、共有入力、パッケージ、依存成果物キー、SDK、Generator、native toolchain、関連プロパティ、ビルド処理の版から作る。パスと辞書の順序を正規化し、同一の宣言入力から同一キーを得る。作業ツリーの時刻だけで同一性を決めない。

保存するのはDLL単体ではない。参照アセンブリ、PDB、実行時設定、コンテンツ、native資産、必要な生成物をマニフェストで管理する。絶対パスを含むobjを無条件に共有せず、復元可能な出力と再評価が必要な状態を分ける。

未変更依存の成果物がない場合は次のモードを選ぶ。

- 既定の`BuildMissing`は必要な依存だけを追加ビルドし、理由を記録する。
- `RequirePrebuilt`は影響外の依存のコンパイルを禁止し、欠落時に非ゼロで終了する。

例えばSignalsのテスト変更に対して製品成果物が欠落している場合、前者はSignalsもビルドし、後者は成果物キーと欠落を報告して停止する。クリーン環境でキャッシュなしに「依存DLLを一切ビルドしない」とは保証しない。

出力の復元は一時領域で内容を検査してから確定する。キャッシュは信頼境界ごとに分離し、未信頼のPRから信頼済み成果物を上書きさせない。破損またはキー不一致の成果物は隔離して欠落と同様に扱い、BuildMissingでは必要な工程を再ビルドする。RequirePrebuiltでは影響外の依存なら失敗し、影響内のBuild工程は許可する。期待キー、取得元、検査失敗理由を報告し、不正なパスや信頼境界への違反は両モードで即時失敗する。

### 計画を実行の許可リストにする

各工程を`Reuse`、`Build`、`Publish`、`Verify`として保存する。計画には選択理由、baseとhead、作業ツリー入力の指紋、構成、toolchain、計画形式の版を含める。実行時に入力を再確認し、変更があれば再計画を要求する。

workerは許可されたプロジェクト構成だけをコンパイルする。`BuildProjectReferences=false`だけに依存せず、参照アセンブリの配置・解決とMSBuildのコンパイル許可検査を接続する。生成器やnativeへの入れ子呼出しも検査し、対象外のコンパイルを検出したら失敗させる。

例えば計画がAudioを対象外としているのに、そのCscやnative compilerが起動した場合は成功としない。コンパイル開始のログとMSBuildのbinlogを計画の許可集合と照合する。既存の再コンパイル禁止検査は、移動後の`modules/`とプロジェクト構成にも対応させる。

Falloutは計画に従ってworkerを起動する。共通依存は一度だけ実行し、構成別の出力先と排他で同じbinやobjへの競合を防ぐ。独立工程だけを資源上限内で並列実行し、失敗した工程の利用者は実行しない。

キャンセル時は新しい工程を開始せず、子プロセスの終了を待って一時出力を破棄する。非ゼロ終了、欠落成果物、キャンセルを成功した再利用成果物として保存しない。

targetは計画全体を無条件に実行しない。CompileAffectedは必要なReuseとBuildだけ、PublishTestCpuはCPUテストに必要なPublishだけ、TestCpuはCPUのVerifyだけを要求する。他の名前付きtargetも同じ方法で該当する工程を選ぶ。

実行器は要求されたIDだけを実行する。要求集合の外にある前提工程は、同じ入力キーの完了記録と実物の出力を照合する。例えばTestCpuの前にpublishが完了していなければ失敗し、暗黙にビルドやpublishへ進まない。

完了記録には計画の識別子、工程ID、入力キー、出力のマニフェストを保存する。コンパイル済み成果物の確認と異なり、過去のVerify成功を新たな実行要求の省略理由にしない。各起動の検証結果は別に記録する。

### 検証とCIを同じ計画へ接続する

CPU、GPU、Browserなどの既存の名前付きtargetは維持する。`--plan`指定時は計画内の該当検証だけを選び、必要なbuildとpublishが完了していることを確認する。検証workerからの暗黙のrestoreやコンパイルは禁止する。

既存テスト結果の存在だけで検証を省略しない。例えばDLLが再利用できても、変更した実装の利用側テストは実行する。BrowserとAOTのpublishはCompileと区別し、それぞれの入力キーで管理する。

CIはOS、architecture、GPU、権限、成果物の保存・転送を担当する。対象選択はC#側で行い、環境ごとの計画を集約して必要な検証の完了を判定する。全体検証用の入口も残し、差分計画の検証漏れを比較できるようにする。

### C#内部契約の差分

製品の公開APIやアセンブリ名は本判断だけでは変更しない。追加する内部契約の抜粋を以下に示す。CLIはこれらを呼ぶアダプターとし、Git操作、MSBuild評価、キャッシュI/Oを計画ロジックへ直接混在させない。

```diff
+using System.Collections.Immutable;
+using System.Threading;
+using System.Threading.Tasks;
+
+namespace Lumyte.Build.Planning;
+
+internal enum MissingArtifactPolicy { BuildMissing, RequirePrebuilt }
+
+internal sealed record PlanningRequest(
+    string BaseRef,
+    string HeadRef,
+    bool IncludeWorkingTree,
+    MissingArtifactPolicy MissingArtifacts);
+
+internal sealed record BuildPlan(
+    int SchemaVersion,
+    string BaseCommit,
+    string HeadCommit,
+    string InputFingerprint,
+    ImmutableArray<PlannedAction> Actions);
+
+internal enum ActionKind { Reuse, Build, Publish, Verify }
+
+// VariantKeyはTFM、RID、Configuration、関連プロパティを含む。
+internal sealed record PlannedAction(
+    string Id,
+    ActionKind Kind,
+    string ProjectPath,
+    string VariantKey,
+    string InputKey,
+    ImmutableArray<string> PrerequisiteIds,
+    ImmutableArray<string> Reasons);
+
+internal interface IBuildPlanner
+{
+    // 入力や境界が不正なら失敗し、製品コンパイルへ進まない。
+    Task<BuildPlan> CreateAsync(
+        PlanningRequest request, CancellationToken cancellationToken);
+}
+
+internal interface IPlanExecutor
+{
+    // 入力の一致を確認し、許可された工程だけを実行する。
+    Task ExecuteAsync(
+        BuildPlan plan,
+        ImmutableArray<string> requestedActionIds,
+        CancellationToken cancellationToken);
+}
```

次は提案する内部APIの利用例である。CLIアダプターが読み取り処理とworkerを構成する部分は省略している。

```csharp
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Lumyte.Build.Planning;

// CLIアダプターが実装を渡す。ここでは計画からBuildだけを実行する。
static async Task PrepareAsync(
    IBuildPlanner planner, IPlanExecutor executor, CancellationToken token)
{
    var request = new PlanningRequest(
        "origin/main", "HEAD", false, MissingArtifactPolicy.RequirePrebuilt);
    BuildPlan plan = await planner.CreateAsync(request, token);
    var selected = ImmutableArray.CreateBuilder<string>();
    foreach (PlannedAction action in plan.Actions)
    {
        if (action.Kind is ActionKind.Reuse or ActionKind.Build)
        {
            selected.Add(action.Id);
        }
    }

    await executor.ExecuteAsync(plan, selected.ToImmutable(), token);
}
```

`Actions`は依存を持つ有向非巡回グラフとし、循環、参照先ID欠落、重複IDを実行前に拒否する。実行器は正規化された入力を再照合し、不正な計画や古い計画を補正して続行しない。CLIは例外や失敗結果を非ゼロ終了へ変換する。

## 検討した代替案

- **module.jsonを別に置く案**: 自由な構造を持てるが、IDEのプロジェクト一覧と所属一覧が重複する。`.slnx`のPropertiesとMSBuild入力へ責務を分ける。
- **フォルダ名だけで所属を決める案**: 設定が少ないが、共有プロジェクトと公開窓口を表現できない。所属と公開情報を明示する。
- **巨大なカテゴリ集約だけを公開する案**: 入口は少なくなるが、無関係なバックエンドや機能まで依存に入る。独立した機能単位の窓口を使う。
- **Gitのパスフィルターだけで対象を選ぶ案**: CI設定は単純になるが、参照先変更、共有入力、生成器を追跡できない。評価済みグラフと追加入力を使う。
- **MSBuildの増分判定だけに任せる案**: ローカルでは既存出力を利用できるが、クリーンなワーカーの対象選択と未変更DLLの再利用を保証しない。コンパイル自体の増分判定はworkerに残す。

## 結果と影響

機能の所属、公開境界、IDEで開く単位が一致する。差分の検証対象と成果物再利用を同じグラフから説明できる。モジュール間の公開窓口を整理しても、既存の共有Runnerや集約DLLが大きい間は差分範囲も広いままである。

設定、入力収集、成果物キー、信頼境界、MSBuild出力解決が保守対象になる。`.slnx`を開く通常のIDE操作だけでは境界違反を防げないため、C#の検査を必須ゲートにする。フォルダ移動では相対パス、import、native入力、文書取り込み、パッケージ資産、既存の禁止検査を同時に照合する。

受け入れ条件は以下のとおりである。

- 内部実装への不正な参照を、経路と役割を添えて拒否する。
- 独自Propertiesが対応SDK、IDE、ライブラリの往復保存で保持される。
- 条件付き参照、複数TFM、RID、Analyzer、共有入力、削除・移動を選択テストで網羅する。
- 同じ入力から同じキーと工程の集合を得る。古い計画と未宣言入力を検出する。
- テストだけの変更で製品DLLへ影響を逆流させない。
- キャッシュ欠落と破損を両モードで検証し、未変更DLLのコンパイル禁止を実測ログで確認する。
- CPU、GPU、Browser、native、AOT、実行文書の対象を全体検証と比較し、必要な工程の漏れを検出する。
- 未対応環境、キャンセル、worker失敗を成功として集約しない。

文書の書式検査はこれらの動作保証を代替しない。
