# モジュール別ビルドエンジン

`Build.slnx`がビルドエンジン、専用テスト、起動用runnerの所属を定義する。公開窓口は`Lumyte.Build`だけとし、製品DLLへは依存しない。ルートの`build/`にあるFallout targetから呼び出す。

## 独立した準備と検証

リポジトリの`global.json`に一致するSDKを使用する。

```sh
dotnet build modules/build/src/Lumyte.Build -c Release
dotnet test modules/build/tests/Lumyte.Build.Tests -c Release
dotnet build build -c Release
LUMYTE_TEST_NATIVE_RUNNER="$PWD/build/bin/Release/net10.0/_build.dll" \
  dotnet test modules/build/tests/Lumyte.Build.IntegrationTests -c Release
```

上の結合テスト例はPOSIX shell用である。LUMYTE_TEST_NATIVE_RUNNERを指定しない場合、通常のdotnetからrunnerを呼ぶ結合テストはスキップする。専用CIではrunnerを準備して全件実行する。

テストfixtureは一時ディレクトリに生成する。fixture内のプロジェクトと生成物は通常のモジュール探索へ含めない。

## 段階的な導入

既存プロジェクトはモジュールのslnxから現在のパスを明示参照する。最初の公開窓口は既存のモジュール間依存を維持する一覧であり、物理的なファイル移動や既存CIの置換は独立して行う。テスト・サンプル以外の内部参照は明示した例外だけを許可する。

キャッシュは成果物の入力キーで分離し、必要なものだけを復元する。キャッシュの存在だけでテスト実行を省略しない。共有キャッシュを使う場合は信頼境界ごとに保存先と書込権限を分離する。

## 差分計画と成果物再利用

```sh
dotnet run --project build -c Release -- --target CheckBoundaries
dotnet run --project build -c Release -- --target PlanAffected --base origin/main
dotnet run --project build -c Release -- --target CompileAffected --build-plan-file artifacts/plans/affected.json
dotnet run --project build -c Release -- --target PublishTestCpu --build-plan-file artifacts/plans/affected.json --no-build --no-restore
dotnet run --project build -c Release -- --target TestCpu --build-plan-file artifacts/plans/affected.json --no-build --no-restore
```

Falloutの既存`--plan`は工程の表示に使うため、保存した差分計画には`--build-plan-file`を指定する。未コミット入力を対象にする場合はPlanAffectedへ`--include-working-tree`を渡す。`--missing-artifacts RequirePrebuilt`は未変更依存のキャッシュ欠落時にコンパイルせず失敗する。

生成した計画は入力とHEADを固定する。ソース、構成、toolchainが変わった場合は再計画する。キャッシュの復元に必要な参照アセンブリも保存し、過去のテスト成功を理由に新たなVerifyを省略しない。

## native工程

Rustは利用側csprojまたはcrate側targetsの`LumyteCargoBuild`、C++は`LumyteCMakeBuild`、Pythonスクリプトは`LumytePythonBuild`で宣言する。CMakeのtarget名は予約済みMSBuildメタデータ`Target`ではなく、`CMakeTarget`を使う。追加ファイルは`LumyteNativeInput`のPathメタデータへ記述し、空のglobでもRequiredを検査できるようにする。

`src/Lumyte.Build/MSBuild/Lumyte.Native.targets`を利用側からimportする。通常ビルドと計画実行は同じnative workerを利用し、準備済み成果物を使う経路からコンパイラーを再起動しない。実行時配置、生成binding、nativeリンク、pack、publishの用途を別々に宣言する。

専用テストは小さなCMake共有ライブラリとCargoのcrateを実際にビルドするため、C++ compiler、CMake、Cargo、Rustcが必要である。必要なtoolchainがない場合に検証済みとは扱わない。

## 製品CIへの接続範囲

この変更ではビルドエンジン、専用CI、既存プロジェクトの所属定義を導入する。既存の製品CIを一括で置換せず、製品ファイルの物理的な移動も行わない。

通常のFallout `Compile`も差分計画と同じエンジンを使う。指定したsolution/projectの依存closureをプロジェクト・構成・TFMごとに計画し、未変更の独立したDLLを別のプロジェクトの変更で作り直さない。出力は`artifacts/build/variants/`へ分離する。SDKを使った`tests/Categories/Test*.proj`のbuild/publishもカテゴリ定義から共通入口へ接続する。直接の製品`dotnet build <csproj>`を管理対象DLLキャッシュへ透過的に置き換えるものではない。

native工程のmanifest・script・引数・入力・成果物は各projectの`Native.Build.targets`に宣言する。共通キャッシュはCargo・CMake・Pythonのtool providerだけを選択し、製品名やbackend名を列挙しない。provenance検証とRID別package要件も利用側projectが保持する。Browser staticlibと実行ファイルのUnix modeを保持する。Slangはプロジェクトvariant単位のbundleとして保存し、準備済み成果物の埋め込みからcompilerを再起動しない。未宣言のnative資産やshaderの探索条件は、対応済みproducerが一つあるだけでは許可しない。

Publish、Browser/AOT publish、Packは管理対象ビルドと別のstage成果物として保存する。配布profile、引数、依存キー、実際の準備済みDLL、toolchainを入力に含める。文書宣言生成とNamedColors生成も入力・generatorの実装に基づく成果物を保存する。生成結果の検証とテスト成功そのものはキャッシュしない。

`NoBuild`はキャッシュ不足時のコンパイル・tool bootstrapを許可しない。通常のno-build publish/packは準備済み依存を復元した後、必要ならコンパイルしない配布処理を実行する。Browser/AOTテスト用の既存NoBuild入口は、既存の公開成果物を検査する契約を維持する。`NoRestore`ではSDK restoreも実行しない。

キーは入力内容・入力一覧・参照variant・構成・実ツール・宣言した環境を区別する。 復元したDLLは元の生成物そのものであり、その生成時のrevision/SourceLinkメタデータを保持する。現在のHEADへ版情報だけを書き換える処理は行わない。保存直前にも入力を再照合し、実行中に入力が変わった結果を古いキーへ保存しない。壊れたentryは隔離し、安全でないパスは即座に拒否する。cache-engine自身の版情報に製品のGit commitを埋め込まず、製品だけの変更で全entryを無効にしない。

CIのbuild producerは`cache-build-artifacts`からentryだけを復元・保存する。workflow・job・OS/architecture・PR/ref・SDKで保存領域を分け、receiptを転送しない。テスト専用consumerへtool bootstrapやコンパイルを持ち込まない。

ジョブ間転送は`ExportBuildCache --categories Cpu,Integration,Gpu`で選択した通常BuildPlanの既存entryを`artifacts/build-transfer/`へ渡す。テスト専用entry・カテゴリ別bundle・SDK publishは作らず、共有依存のpayloadはキーごとに一つだけ保持する。`--project` / `--projects-json`でも選択できる。同一runに必須のentryは一つのrun artifactで渡し、GitHub Cacheの退避やmissに依存しない。consumerは`dotnet <bundle>/metadata/client/_build.dll --target RestoreBuildCache --build-cache-bundle <bundle> --categories Cpu --no-build`で同じentryを通常のSDK出力先へ復元する。Git revision・ソース入力・SDK・ホスト・内容hash・権限・出力境界を検証し、選択外のproject出力は配置しない。SDKメタデータとNuGetの復元は許可するが、製品コンパイルやnative生成は許可しない。復元後は元の`.csproj`へ`dotnet test <project> -c Release --no-build --no-restore`を実行する。テスト結果はキャッシュしない。補助実行用projectも同じentryから`artifacts/runtime-support/`へ配置する。Browser/AOTの実際のpublishは保持する。

対応工程の実装と全環境の実行検証は区別する。Windows/D3D12、Browser workload、各RIDのnative配布は、その環境のtoolchainと実行結果で検証する。Linux上のfixture成功を他環境の成功とは扱わない。

## Git処理の境界

Gitコマンド、refの解決、merge-base、差分・入力一覧の取得、評価用スナップショットの作成と解放は、Fallout側の`build/GitBuildSource.cs`へ置く。PlanAffected・CiCpu・native単独工程の入口がこのアダプターを構成する。

エンジンは`IRepositorySource`から基準・対象の評価ディレクトリ、解決済みコミット、変更パス、入力一覧を受け取る。Gitを直接起動しない。実行時のHEADと新規入力の検査も同じ入口から渡したsourceで行い、検証元のないGit由来計画は実行しない。

テストではFallout側のアダプターを共有してGit連携を検証し、固定したsourceデータだけでも計画器を検証する。

## 依存制約の専用検証

`architecture-linux-x64`は両CPU jobとは独立して、checkoutと`setup-dotnet`だけを前提に次を実行する。依存イメージの解決、コンテナ、環境初期化、native toolchainの準備は行わない。製品DLLやnativeをビルドせず、Release構成の各TFM・参照プロパティを評価する。Git差分による省略は行わない。テストカテゴリは`Architecture`とし、差分CPUのVerify対象には含めない。

```sh
dotnet test modules/build/tests/Lumyte.Build.ArchitectureTests/Lumyte.Build.ArchitectureTests.csproj -c Release
```

`.slnx`の所有者・公開境界・例外宣言と、CPUテストが他カテゴリのテストを参照しないこと、明示的にhost-freeとしたMaps/Inputの推移依存、fakeの参照先、既存ソース配置の回帰条件をxUnitで検証する。Test/Sampleによる製品内部への参照は従来どおり許可し、CPU以外のテストやnative全般を一律に禁止しない。集約ゲートはこのjobの成功を要求する。

See [unified Test and Benchmark selection](../../docs/development/verification-entrypoints.md) for category, project, affected-only and runner argument options.

ビルド成果物の再利用索引は`artifacts/build/cache/commits/<git-hash>/`に置く。payloadは従来と同じ`entries/<input-key>/`に一つだけ保持する。GitHub CacheはHEADから到達可能な履歴をtopological順に調べ、最も近い利用可能なアーカイブを復元する。GitHubの読み取り専用キャッシュ一覧から復元可能なref内の候補を取得して履歴順で一つに絞るため、Actions Cacheの最大10キー制限を超えない。兄弟ブランチや更新時刻では検索しない。アーカイブ内に必要entryがない場合は通常のmissing-artifactポリシーに従い、厳密モードではコンパイルせず失敗する。

C#コーディネーターは、依存が完了して出力ディレクトリが重複しない管理Buildを最大2件並列実行する。Native処理・Publish・テストは排他実行し、失敗時は並列workerをキャンセルして全件終了を待つ。各アクション後の入力・toolchain・環境検証は省略しない。
