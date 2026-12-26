# ADR-0005: モジュールのソリューション定義を使うC#差分ビルド

- 状態: 採用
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
- [build/Build.Parley.cs](https://github.com/ikihiki/Lumyte/blob/bba85ae3f17b615c87f5b3ce130ceff3c6c13bea/build/Build.Parley.cs)の`Build.BuildAsync`はCargoを起動し、NativeとBrowserのライブラリを作る。
- [build/Targets/ParleyNative.targets](https://github.com/ikihiki/Lumyte/blob/bba85ae3f17b615c87f5b3ce130ceff3c6c13bea/build/Targets/ParleyNative.targets)の`BuildLumyteParleyNative`はホストと異なるRIDのソースビルドを拒否する。
- [build/Build.Direct3D12.cs](https://github.com/ikihiki/Lumyte/blob/bba85ae3f17b615c87f5b3ce130ceff3c6c13bea/build/Build.Direct3D12.cs)の`Build.BuildDirect3D12NativeAsync`はCMakeのconfigureとbuildを実行する。
- [native/lumyte_graphics_d3d12/CMakeLists.txt](https://github.com/ikihiki/Lumyte/blob/bba85ae3f17b615c87f5b3ce130ceff3c6c13bea/native/lumyte_graphics_d3d12/CMakeLists.txt)はWindowsとAgility SDKを要求する。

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
  --target CompileAffected --build-plan-file artifacts/plans/affected.json

dotnet run --project build -c Release -- \
  --target PublishTestCpu --build-plan-file artifacts/plans/affected.json --no-build --no-restore

dotnet run --project build -c Release -- \
  --target TestCpu --build-plan-file artifacts/plans/affected.json --no-build --no-restore
```

`PlanAffected`は製品をコンパイルしない。SDK、パッケージ、importの評価準備は必要になり得るが、生成物のないことを理由に製品ビルドへ進まない。計画の既定出力は`artifacts/plans/affected.json`とし、保存前に入力を検証する。

Falloutの`--plan`は既存の工程表示用として保持し、保存済み差分計画には`--build-plan-file`を使う。計画用の引数と既定値は以下のとおりである。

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
build/                   # Falloutの薄い起動用プロジェクト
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

### ビルドエンジンもモジュールとして管理する

差分計画、成果物管理、CargoとCMakeの共通処理を`modules/build/`へ置く。初期の公開窓口は`Lumyte.Build`一つとし、workerも同じプロジェクト内に実装する。独立した拡張アセンブリが必要になるまではAbstractionsを作らない。

```text
build/
  _build.csproj                     # Falloutの起動、引数とtargetの接続
modules/build/
  Build.slnx
  Directory.Build.props             # 製品用hookから隔離
  Directory.Build.targets
  src/Lumyte.Build/
    Planning/
    Execution/
    Artifacts/
    Cargo/                          # 定義の読込、入力収集、Cargo起動
    CMake/                          # 定義の読込、入力収集、CMake起動
    MSBuild/
      Lumyte.Native.targets         # 通常buildと同じworkerを接続
  tests/
    Lumyte.Build.Tests/
    Lumyte.Build.IntegrationTests/
    Fixtures/
  docs/
```

`Build.slnx`にはエンジン、テストと起動用`build/_build.csproj`を登録し、起動用プロジェクトのRoleはToolとする。起動側は公開窓口だけをProjectReferenceで参照する。エンジンは製品DLLを参照せず、製品をファイルと評価情報として扱う。

起動前の準備は通常の.NET SDKによるrestoreとbuildで行う。ビルドモジュールとrunner自身には製品用native hookをimportせず、準備のために自分の差分計画を要求しない。実行中の出力は不変にし、別構成の起動用出力へ再ビルドする。

例えばビルドモジュールのテストは次のように直接実行する。これは提案する配置であり、差分計画やFalloutの起動成功を前提にしない。

```sh
dotnet test modules/build/tests/Lumyte.Build.Tests -c Release
dotnet test modules/build/tests/Lumyte.Build.IntegrationTests -c Release
```

単体テストは固定したグラフ、差分、成果物一覧を与える。統合テストはfixtureを一時領域に複製し、実際のGit、MSBuild、Cargo、CMakeと対話する。必要なtoolchainを持つワーカーで実行し、未実行を成功と報告しない。

Fixturesと生成物をモジュール・製品・全体ビューの探索から除外する。`Lumyte.Build`内の内部実装の検証にはテストへの限定したfriend accessを使い、テストのために製品向けAPIを公開しない。起動側が使う計画と実行の契約だけをpublicにする。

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

参照の解決は選択したSDKのMSBuildで評価した項目とプロパティを使い、依存グラフをC#側で構築する。評価を別プロセスへ隔離し、SDKのアセンブリロード状態をrunnerへ共有しない。ProjectReference、Analyzer、共有ソース、import、埋め込み資産、実行時資産を記録する。MSBuildのプロジェクトXMLだけを直接読む方法で条件評価を代用しない。

生成器、native、シェーダー、文書のコード取り込みは専用の入力収集処理で補う。製品側の入力はMSBuildの独自Itemかworkerの入力情報として宣言し、モジュールの`.slnx`へ依存一覧を複製しない。暗黙のダウンロードや未宣言の環境入力が残る成果物は再利用不可とする。

例えばMarkdownの一文だけを変えた場合は文書検査を選ぶ。実行可能なコードブロックを取り込むGeneratorがあれば、その文書から生成アセンブリへの辺も辿る。共有Runnerが全例を一つのDLLへ含める間は、そのDLL全体が入力変更の対象になる。

### RustとC++の定義を利用側モジュールへ置く

言語固有の内容はCargoとCMakeを正本とし、C#は実行構成、依存、成果物の受け渡しを管理する。利用側の`.csproj`はMSBuild Itemで必要なnative工程を宣言する。`.slnx`へコマンド列を書かず、共通エンジンにもParleyなどの個別パスを固定しない。

Rustは`LumyteCargoBuild`、CMakeを使うC++は`LumyteCMakeBuild`、Python scriptは`LumytePythonBuild`という独自Itemを使用する。同名のMSBuild Taskクラスを要求するものではない。評価済みItemをC#のReaderが定義へ変換し、Workerが実行する。

共通層はビルドツールでproviderを選び、製品名やbackend名のswitch／登録表を持たない。manifest、script、argv、SDK入力、配布先、provenance検証とpackage要件は各projectの宣言へ置く。通常のhookは呼び出し元の評価済みItemをinvocation専用JSONへ保存し、任意の条件付きプロパティを保持したままReaderへ渡す。NoBuildではそのtaskも事前ビルド済みのDLLを使い、inline compilerやbootstrapを起動しない。

#### RustをCargoでビルドする

Cargoのmanifest、workspace、lock file、featuresとcrate種別はRust側で管理する。利用側は必要なpackage、profile、出力の種類を選ぶ。以下は`modules/text/src/Lumyte.Text.Parley/`の提案例であり、package名は基準コードの`native/lumyte_text_parley/Cargo.toml`に対応する。

```xml
<ItemGroup>
  <LumyteCargoBuild Include="../../native/parley/Cargo.toml">
    <Id>parley</Id>
    <Package>lumyte_text_parley</Package>
    <Profile>release</Profile>
    <ArtifactKind>cdylib</ArtifactKind>
  </LumyteCargoBuild>
</ItemGroup>
```

提案する評価規則は以下のとおりである。

- Includeは宣言元プロジェクトからの相対manifestパスとする。importから宣言する場合は`$(MSBuildThisFileDirectory)`で基準を明示する。
- PackageとArtifactKindは必須とする。ArtifactKindは`cdylib`か`staticlib`とし、manifestのlib targetと照合する。
- Profileは省略時にConfigurationのDebugを`dev`、Releaseを`release`へ対応させる。他のConfigurationは明示指定を要求する。
- Featuresは省略時に空、NoDefaultFeaturesは省略時にfalseとする。Cargoのdefault featuresの定義はmanifestに残す。
- RustToolchainは固定した共通設定から解決する。上書きは版を明示し、TargetTripleは対象RIDから検証済みの対応表で解決する。

次は上記の定義をLinux x64で実行する場合のコマンド相当である。実際には共通Workerが検証したtoolchainを選び、引数配列で起動する。

```sh
cargo build --manifest-path modules/text/native/parley/Cargo.toml \
  --package lumyte_text_parley --profile release \
  --target x86_64-unknown-linux-gnu --locked \
  --target-dir artifacts/native/parley/linux-x64/release/cargo \
  --message-format=json-render-diagnostics
```

CargoのJSONから要求したpackageのlib targetと対象アーキテクチャの成果物を選ぶ。`cdylib`と`staticlib`が同時に生成される場合も、全ファイルを無条件に配布しない。未知の種類、欠落、複数候補の未解決は失敗とする。

Browser用staticlibは独立した構成として扱う。`browser-wasm`を汎用のWasm tripleへ単純変換せず、Emscripten、nightly、build-std、crate種別を持つ明示的な設定を要求する。既存のParley Browser経路の`cargo rustc`、固定workloadのSDK、専用Pythonなどの条件を保持し、通常のCargo buildで代用しない。

#### C++をCMakeでビルドする

C++のソース、言語標準、コンパイルオプション、リンク先はCMakeに定義する。C#側はCMakeのソースディレクトリ、対象target、generator、toolchainと構成を選ぶ。例えばDirect3D 12の利用側は次のように宣言する。

```xml
<ItemGroup>
  <LumyteCMakeBuild Include="../../native/direct3d12">
    <Id>direct3d12</Id>
    <CMakeTarget>lumyte_graphics_d3d12</CMakeTarget>
    <SupportedRids>win-x64;win-arm64</SupportedRids>
    <ArtifactKind>SharedLibrary</ArtifactKind>
    <Generator>Ninja</Generator>
    <Configuration>$(Configuration)</Configuration>
    <Definitions>AGILITY_SDK_ROOT=$(PkgMicrosoft_Direct3D_D3D12);AGILITY_CHANNEL=$(LumyteAgilityChannel)</Definitions>
  </LumyteCMakeBuild>
</ItemGroup>
```

IncludeはCargoと同じパス規則を使い、`CMakeLists.txt`が存在するディレクトリを指定する。CMakeTargetとArtifactKindを必須とし、ArtifactKindは`SharedLibrary`か`StaticLibrary`を選ぶ。GeneratorとConfigurationは省略時に検証済みの共通設定とMSBuildのConfigurationから解決する。

DefinitionsはMSBuildでescapeされたセミコロン区切りの`名前=値`とする。重複キー、空の名前、出力先などWorkerが管理するキーへの上書きは拒否する。ToolchainFileを指定する場合は解決したパスと内容も入力に含める。

WorkerはCMakeのconfigureを行い、その後`cmake --build`で指定targetだけをビルドする。単一構成generatorにはconfigure時の`CMAKE_BUILD_TYPE`、複数構成generatorにはbuild時の`--config`を設定する。例えばNinjaのRelease構成では次の順序となる。

```sh
cmake -S modules/graphics/native/direct3d12 \
  -B artifacts/native/direct3d12/win-x64/Release -G Ninja \
  -DCMAKE_BUILD_TYPE=Release -DAGILITY_CHANNEL=Stable \
  -DAGILITY_SDK_ROOT=artifacts/example-agility-sdk
cmake --build artifacts/native/direct3d12/win-x64/Release \
  --target lumyte_graphics_d3d12 --parallel 2
```

Agility SDKの例示パスは解決済みパッケージの実際の場所に置き換える。CMake File APIの対象構成とtargetの成果物情報から出力を取得し、リンクに必要なimport libraryと実行用DLLを区別する。CMakeのbuildツリーを再利用成果物としてそのまま配布しない。

SupportedRidsを指定した定義は、セミコロン区切りで許可したRID以外を計画時に拒否する。省略時も検証済みホストとtargetの対応を要求し、クロスコンパイルを暗黙に許可しない。ホスト、compiler、SDKとtargetの対応を検査する。例えばDirect3D 12のLinuxビルドや未対応のクロスコンパイルは計画時に拒否する。RIDから文字列を変えるだけでWindows ARM64などのtoolchainが準備できたとは見なさない。

#### 共通処理と通常のdotnet buildを接続する

定義Reader、CargoWorker、CMakeWorker、PythonWorkerと`Lumyte.Native.targets`は`modules/build/src/Lumyte.Build/`に置く。評価済み宣言を渡す小さなMSBuild taskだけは`Lumyte.Build.MSBuild`へ分離し、SDKのtask契約をrunnerのruntime依存へ持ち込まない。C#側の定義オブジェクトは評価済みItemから生成する内部データであり、利用モジュールに実行可能なC#スクリプトを置く方式は採らない。

同じmanifestまたはCMake source、構成、toolchain、対象target、features、オプションが一致する工程は共通化する。利用側プロジェクトや呼出し順によってキーを変えない。出力先は正規化した工程キーごとに分離して排他する。

通常の`dotnet build`も同じReaderとWorkerへ接続する。共通targetsは起動用runnerのnative単独工程を呼び、全体ビルドや自分自身の準備へ再入しない。初回だけは製品hookから独立した起動用runnerを準備し、複数の製品から同時に準備する場合も同一出力への書込を直列化する。

差分実行では計画IDと工程IDを渡し、対象外のnative工程を拒否する。再利用工程ならCargoもCMakeも起動せず、必要な成果物を配置する。DesignTimeBuildではnativeビルドを起動しない。

#### 追加の入力と出力の用途を宣言する

native定義のIdは宣言元プロジェクト内の識別子とする。省略時はItem種別と正規化したIncludeから生成する。補助ItemのBuildは同じプロジェクト内のIdを参照し、不明なIDと重複IDを拒否する。Idは参照用の別名であり、同一工程の共有キーには含めない。

補助Itemは次の意味を持つ。

- `LumyteNativeInput`は追加のファイル入力とする。Includeはプロジェクト内で一意な宣言名とし、パスかglobを必須のPathメタデータへ保持する。Pathはプロジェクト基準で解決し、Requiredは既定でtrueとする。globが空、またはファイルが欠落した場合は計画を失敗させる。Required=falseの場合も不在という状態をキーに含める。
- `LumyteNativeEnvironment`は追加の環境入力とする。Includeは環境変数名、Requiredは既定でtrueとする。未設定と空文字を区別し、必要な値が未設定なら失敗する。値はキーへ含めるがログへそのまま出さない。
- `LumyteNativeOutput`は成果物と利用側の用途を対応付ける。Usageは`Compile`、`Link`、`Runtime`、`Pack`、`Publish`の一つ以上を指定し、省略を許可しない。複数値はMSBuildのセミコロン区切りとする。

Path内のglobはMSBuildのIncludeで展開させず、Readerが宣言を受け取ってから展開する。これにより空一致でも宣言が消えず、Requiredを検査できる。globは`*`、`?`、`**`を使え、glob結果を正規化して順序を固定する。

Inputの既定範囲はmanifestまたはCMakeソースのディレクトリ全体とし、Cargoのworkspace内path依存などの解決結果も加える。出力ディレクトリと宣言した生成ファイルは入力から除き、同じファイルを入力と生成出力に重複指定した場合は拒否する。importからの相対パスは先の宣言規則に従う。

OutputのOriginは`Artifact`を既定とする。この場合のIncludeは`Library`、`ImportLibrary`、`DebugSymbols`、Cargo binの`Executable`、明示的に要求した`StandardLibraryNotices`、またはPython宣言のartifact mapのキーであり、toolの検証済み出力を表す。存在しない種類を必須指定した場合は失敗する。

Originが`BuildOutput`ならIncludeは工程固有の出力領域からの相対パスとする。Workerはその場所をCargoの環境変数`LUMYTE_NATIVE_OUTPUT`とCMakeの同名の予約definitionでproducerへ渡す。build.rsやCMake側が生成先として使用する契約であり、生成処理そのものは言語側に残す。

Originが`Project`ならIncludeはプロジェクト基準の既存ファイルとし、ライセンスなどの同梱に使う。このファイルも工程の入力として自動登録する。OutputのIncludeはワイルドカードを含めない一つの識別子かファイルパスとし、複数ファイルはItemを分ける。いずれのOriginでもRequiredは既定でtrueとし、生成後または再利用時に欠落すれば成功としない。任意出力の不在もマニフェストに記録する。

次はParley定義の利用側が実行用ライブラリとライセンスの用途を宣言する例である。上記のIdと同じItemGroupまたは同じプロジェクトの別ItemGroupへ記述する。

```xml
<ItemGroup>
  <LumyteNativeInput Include="parley-notices">
    <Build>parley</Build>
    <Path>../../native/parley/THIRD-PARTY-NOTICES.md</Path>
  </LumyteNativeInput>
  <LumyteNativeEnvironment Include="CARGO_ENCODED_RUSTFLAGS">
    <Build>parley</Build>
    <Required>false</Required>
  </LumyteNativeEnvironment>
  <LumyteNativeOutput Include="Library">
    <Build>parley</Build>
    <Usage>Runtime;Pack;Publish</Usage>
  </LumyteNativeOutput>
  <LumyteNativeOutput Include="../../native/parley/THIRD-PARTY-NOTICES.md">
    <Build>parley</Build>
    <Origin>Project</Origin>
    <Usage>Pack;Publish</Usage>
  </LumyteNativeOutput>
</ItemGroup>
```

例えば生成bindingをC#へ渡す場合は、BuildOutputの`bindings/Native.cs`をUsage=Compileで宣言する。build.rsが予約された出力先へそのファイルを生成し、共通targetsが解決したパスをCompileへ追加する。CMakeのstaticlibはLibraryをUsage=Link、Windowsのimport libraryはImportLibraryをUsage=Linkとして指定する。

用途は出力を消費する工程を決める。CompileはC#コンパイル、Linkは対象構成のnativeまたはAOTリンク、Runtimeは実行時配置、PackとPublishはそれぞれの配布工程への辺を作る。対象にリンク工程がないのにLinkを宣言した場合など、不整合は計画時に拒否する。

Runtimeは通常のビルド出力、Packは`runtimes/<RID>/native/`、Publishはpublish先を既定の配置先とする。CompileとLinkは解決済みファイルのパスを利用側へ渡す。配置先を変える場合のDestinationはその用途の配置ルートからの相対パスとし、複数用途で場所が異なる場合はItemを分ける。出力名を保持して配置し、衝突と配置ルート外への逸脱は拒否する。

出力に用途宣言がなければconsumerへ自動配布しない。計画はproducerとconsumerの辺をUsageごとに保持する。これにより既存ファイルのライセンス欠落、生成bindingの欠落、C++リンク資産の欠落を共通Workerで報告できる。

#### native入力と利用側への影響を分ける

Cargoの入力にはworkspace内のpath依存、manifest、lock、build.rs、ソース、Cargo設定、toolchain、featuresと関連環境を含める。CMakeの入力にはソース、ヘッダー、included cmake、toolchain file、compilerとlinker、SDK、definitionsを含める。外部ソースと依存パッケージは取得元と版、patch内容を固定する。

CMake File APIやCargo metadata、依存ファイルは収集の補助に使う。初回の入力把握は宣言したソース領域を保守的に含め、build.rsの生成・参照ファイルや外部環境の情報を追加する。実行後の依存情報だけを根拠に新規ヘッダーなどを見落とさない。入力が確定しない工程はコンパイルを許可しても成果物再利用は許可しない。

影響を以下のように分ける。

```text
Rust・C++ソース → native build → DLL・共有ライブラリ・staticlib
                                      ↓
                           copy・pack・publish → 実行テスト
生成されたC# binding・埋め込み資産 → C# compile
staticlib・ヘッダー・import library → 利用側のリンク
```

nativeの実装だけが変わりC#のコンパイル入力が同じなら、C# DLLは再利用し、配布物の再作成と利用側テストを行う。binding、埋め込み資産、リンク入力が変われば該当するコンパイルやリンクも対象にする。nativeソースビルド全体のキーをC# compileへ無条件に伝播させず、工程が消費する成果物の内容キーで判定する。

生成bindingなどの内容が実行前に確定しない場合、最初の計画はnative準備までとし、RequiresReplanningをtrueとする。完了した成果物から入力を確定して再計画し、その後のC# compileを許可する。保存済み計画へ無断でBuild工程を追加せず、変更があっても必ずC#再コンパイルを避けられるとは保証しない。

出力はライブラリだけでなく依存DLL、必要なライセンス、配布用資産もマニフェストで管理する。Runtimeのcopyとpackへの接続はC#側の公開窓口で行い、Runtime資産の参照でも公開境界を迂回しない。ヘッダーなどのcompile依存とRuntime依存を区別しながら、どちらも利用側テストへ影響を伝播する。

Rustのテスト準備は`cargo test --no-run`をBuild工程で行い、JSONからテスト実行ファイルを取得する。Verifyはその実行ファイルを直接起動し、暗黙にコンパイルする`cargo test`を呼ばない。C++もテストtargetをBuild工程で準備し、Verifyではビルド済みのCTest構成を使う。build成功だけでnative機能、Browser、異なるRIDの動作確認を済ませたとは扱わない。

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

例えば計画がAudioを対象外としているのに、そのCscやnative compilerがコンパイルやリンクを開始した場合は成功としない。toolchainの版確認と入力評価はコンパイルとして扱わない。コンパイル開始のログとMSBuildのbinlogを計画の許可集合と照合する。既存の再コンパイル禁止検査は、移動後の`modules/`とプロジェクト構成にも対応させる。

Falloutは計画に従ってworkerを起動する。共通依存は一度だけ実行し、構成別の出力先と排他で同じbinやobjへの競合を防ぐ。独立工程だけを資源上限内で並列実行し、失敗した工程の利用者は実行しない。

キャンセル時は新しい工程を開始せず、子プロセスの終了を待って一時出力を破棄する。非ゼロ終了、欠落成果物、キャンセルを成功した再利用成果物として保存しない。

targetは計画全体を無条件に実行しない。CompileAffectedは必要なReuseとBuildだけ、PublishTestCpuはCPUテストに必要なPublishだけ、TestCpuはCPUのVerifyだけを要求する。他の名前付きtargetも同じ方法で該当する工程を選ぶ。

実行器は要求されたIDだけを実行する。要求集合の外にある前提工程は、同じ入力キーの完了記録と実物の出力を照合する。例えばTestCpuの前にpublishが完了していなければ失敗し、暗黙にビルドやpublishへ進まない。

完了記録には計画の識別子、工程ID、入力キー、出力のマニフェストを保存する。コンパイル済み成果物の確認と異なり、過去のVerify成功を新たな実行要求の省略理由にしない。各起動の検証結果は別に記録する。

### 検証とCIを同じ計画へ接続する

CPU、GPU、Browserなどの既存の名前付きtargetは維持する。`--build-plan-file`指定時は計画内の該当検証だけを選び、必要なbuildとpublishが完了していることを確認する。検証workerからの暗黙のrestoreやコンパイルは禁止する。

既存テスト結果の存在だけで検証を省略しない。例えばDLLが再利用できても、変更した実装の利用側テストは実行する。BrowserとAOTのpublishはCompileと区別し、それぞれの入力キーで管理する。

CIはOS、architecture、GPU、権限、成果物の保存・転送を担当する。対象選択はC#側で行い、環境ごとの計画を集約して必要な検証の完了を判定する。全体検証用の入口も残し、差分計画の検証漏れを比較できるようにする。

### C#の公開窓口の差分

製品の公開APIやアセンブリ名は本判断だけでは変更しない。ビルドモジュールの公開窓口として追加する契約の抜粋を以下に示す。CLIはこれらを呼ぶアダプターとし、Git操作、MSBuild評価、キャッシュI/Oを計画ロジックへ直接混在させない。

```diff
+using System.Collections.Immutable;
+using System.Threading;
+using System.Threading.Tasks;
+
+namespace Lumyte.Build.Planning;
+
+public enum MissingArtifactPolicy { BuildMissing, RequirePrebuilt }
+
+public sealed record PlanningRequest(
+    string BaseRef,
+    string HeadRef,
+    bool IncludeWorkingTree,
+    MissingArtifactPolicy MissingArtifacts);
+
+public sealed record BuildPlan(
+    int SchemaVersion,
+    string BaseCommit,
+    string HeadCommit,
+    string InputFingerprint,
+    ImmutableArray<PlannedAction> Actions)
+{
+    // native準備だけの計画では、実行後に管理対象入力を再評価する。
+    public bool RequiresReplanning { get; init; }
+}
+
+public enum ActionKind { Reuse, Build, Publish, Verify }
+
+// VariantKeyはTFM、RID、Configuration、関連プロパティを含む。
+public sealed record PlannedAction(
+    string Id,
+    ActionKind Kind,
+    string ProjectPath,
+    string VariantKey,
+    string InputKey,
+    ImmutableArray<string> PrerequisiteIds,
+    ImmutableArray<string> Reasons);
+
+public interface IBuildPlanner
+{
+    // 入力や境界が不正なら失敗し、製品コンパイルへ進まない。
+    Task<BuildPlan> CreateAsync(
+        PlanningRequest request, CancellationToken cancellationToken);
+}
+
+public interface IPlanExecutor
+{
+    // 入力の一致を確認し、許可された工程だけを実行する。
+    Task ExecuteAsync(
+        BuildPlan plan,
+        ImmutableArray<string> requestedActionIds,
+        CancellationToken cancellationToken);
+}
```

次は公開窓口の利用例である。CLIアダプターが読み取り処理とworkerを構成する部分は省略している。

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
- **ビルドエンジンを起動用プロジェクト内に置く案**: 初期の構成は小さいが、エンジンとそのテストだけを利用する入口が分かれにくい。通常のモジュールへ分離し、起動前の準備だけをSDKに任せる。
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
- 起動用runnerとエンジンの準備、テストを製品の差分実行なしで行える。
- fixtureを探索から除外し、ビルドモジュールから製品DLLへの依存を拒否する。
- CargoとCMakeの同一定義を一度だけ実行し、直接buildと差分実行で同じ成果物を得る。
- Rustのbuild.rs、C++のヘッダー、SDKやtoolchain変更を入力へ反映する。
- native実装だけの変更ではC#再コンパイルを省き、配布更新と利用側テストを残す。
- Browser staticlib、CMakeの複数構成、クロスコンパイル拒否、欠落したライセンス資産も検証する。

文書の書式検査はこれらの動作保証を代替しない。
