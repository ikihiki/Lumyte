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

Rustは利用側csprojの`LumyteCargoBuild`、C++は`LumyteCMakeBuild`で宣言する。CMakeのtarget名は予約済みMSBuildメタデータ`Target`ではなく、`CMakeTarget`を使う。追加ファイルは`LumyteNativeInput`のPathメタデータへ記述し、空のglobでもRequiredを検査できるようにする。

`src/Lumyte.Build/MSBuild/Lumyte.Native.targets`を利用側からimportする。通常ビルドと計画実行は同じnative workerを利用し、準備済み成果物を使う経路からコンパイラーを再起動しない。実行時配置、生成binding、nativeリンク、pack、publishの用途を別々に宣言する。

専用テストは小さなCMake共有ライブラリとCargoのcrateを実際にビルドするため、C++ compiler、CMake、Cargo、Rustcが必要である。必要なtoolchainがない場合に検証済みとは扱わない。

## 製品CIへの接続範囲

この変更ではビルドエンジン、専用CI、既存プロジェクトの所属定義を導入する。既存の製品CIを一括で置換せず、製品ファイルの物理的な移動も行わない。

既存の専用native・shader hookは、その入力と出力を新しい宣言へ移すまで差分キャッシュの対象として暗黙に扱わない。対応していない入力経路を含む選択は診断付きで停止する。従来のBrowser・AOT・バックエンド専用targetを維持し、保存済み計画での実行には明示的な対応工程を要求する。未対応の経路を成功や対象なしとして扱わない。

保存済み計画を旧来のCompileや未対応targetへ渡すことは拒否する。生成bindingなどnative成果物をC#へ取り込む場合は、最初の計画でnativeを準備し、再計画してから管理対象のビルド・検証へ進む。

検証済みの専用テストとは別に、製品全体のnative・GPU・Browser・AOT実行と既存CIへの全面切替は各モジュールの移行時に確認する。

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
