# テスト

`tests/<カテゴリ>/<プロジェクト名>/`に検証コードを配置します。性能の測定方法は[ベンチマーク一覧](../benchmarks/README.md)を参照してください。

## 実行レーン

テスト本体の依存で分類します。.NET test host自体は「別プロセス」に数えません。

| 入口 | 契約 | CI |
| --- | --- | --- |
| TestCpu | Abstractionより上のmanagedな値・所有権・記録・入力・並行制御。外部機器やbackendはFakeを使い、native library・外部tool・子process・GPUを実行しない | Linux x64のみ |
| TestIntegration | Abstractionと実backendの接続。実ファイル監視・tool起動・Slang・Parley・usvg・Audio・window・通信、および少数の代表正常系 | Linux / Windowsのx64 / arm64 |
| TestGpu | 実backendのshader実行・readback・pixel・native device契約 | Linux x64のsoftware Vulkan、Windowsの既存opt-in条件 |
| TestBrowserGraphics / TestBrowserAudio / TestBrowserUiApplication等 | Browser API境界のみ（WebGPU / WebAudio / DOM / input / history / WASM interop） | Browser platformの統合job |

`tests/Categories/TestCpu.proj`、`TestIntegration.proj`、`TestGpu.proj`が次の排他的globで収集します。

- CPU: `**/*.Tests.csproj`
- GPU: `**/*.Tests.Gpu.csproj`
- Integration: `**/*.Tests.Integration.csproj`

各projectを正本solutionへ登録します。カテゴリはproject名で決まり、実行時のExecutionフィルターでは分類しません。
混在テストのメソッドは`Cpu/`・`Gpu/`・`Integration/`へ分け、テストメソッドを持たないpartial fixtureと依存設定だけを共有します。
Documentationの生成テストもコンパイル時にカテゴリ別で出力します。中間出力とassemblyはprojectごとに独立します。

各カテゴリをpublishし、assemblyごとに依存とデータを独立したdirectoryへ配置します。
実行環境は同梱`_runner/Test<Category>.proj`を呼び、生成済み`projects.txt`からpublished DLLだけを実行します。
checkout、元の`bin/obj`、restore、productの再buildは実行時に不要です。
ソース検査テストは削除し、参照データ、フォント、WebView helperはpublishへ同梱します。
.NET SDKとdriver／外部toolなど、カテゴリが必要とする実行環境は別途用意します。

```sh
dotnet publish tests/Categories/TestCpu.proj -c Release
# category directoryを別のmachineへコピー後:
dotnet msbuild /path/to/Cpu/_runner/TestCpu.proj -target:Test
```

Falloutでは`PublishTestCpu`／`PublishTestIntegration`／`PublishTestGpu`でpublishできます。
`TestCpu`／`TestIntegration`／`TestGpu`は通常publish後に実行し、`--no-build`では既存publishのみを実行します。
TRXは`artifacts/test-results/{Cpu,Integration,Gpu}`へ、切り離したrunnerでは既定でpublish内`results`へ保存します。
詳細・artifact境界は[publish手順](../docs/testing-category-publication.md)を参照してください。

「CPU」は実機・外部backendへの接続を実行しないテストです。Task、thread、worker、同期競合を使うこと自体はIntegrationの条件にしません。状態機械や寿命・並行制御の詳細はFakeを境界へ注入してCPUで検証し、実backendの接続試験と少数の全体正常系をIntegrationへ残します。
混在projectのcompileや埋め込みshader生成には、producer上でnative build toolが必要な場合があります。
Browser・AOT・sample・Rust等は専用targetを維持します。
GPUを使わずに確認できるrectangle poolの所有権・8→10 allocation契約は既存CpuGraphicsDeviceへ移しました。
backend固有のvalidation、native retirement、pixel/readbackの試験はfakeへ置き換えていません。
反復pixel試験のserialなresource再利用・独立所有権境界と測定条件は[GPU resource reuse](../docs/gpu-test-resource-reuse.md)を参照してください。

### CIのsoftware GPU

GPU jobはUbuntu 24.04のまま、[固定したMesa 26.2.4／LLVM 22](../tools/ci/gpu-runtime.json)をprocess単位で使用します。
旧Mesa 25.2.8ではMapのstroke suiteがnative crashするためです。ホストのpackage・libcやprebuilt artifactのABI検証は変更しません。
公式Ubuntu archiveのpackageと選択した8個の共有libraryをSHA256で検証し、GPU job内だけで読み込みます。
cacheも毎回検証し、driverを読み込めなければ失敗します。system driverへのfallbackやGPUテストのskipはしません。

```sh
python3 tools/ci/gpu-runtime.py
source tools/ci/activate-gpu-runtime.sh
```

このoverrideはLinux x64用です。通常の開発環境のactivateには組み込みません。
GPUのnative crash時には`--blame`のtest sequenceを結果artifactへ残し、memory dumpは公開しません。

## 単体テスト

| カテゴリ | 主な検証対象 |
| --- | --- |
| Core | Composition、Execution、Mathematics、Memory、Resources、Settings、Signals、StateMachines、Worlds |
| Animation | 補間、再生境界、イベント、出力とソースの寿命 |
| Input | 登録所有権、通知、Action、Context、設定連携 |
| Graphics | 描画モデル、RenderGraph、リソース、画像効果、文字レイアウト |
| Audio | デコード、リソース登録 |
| Platform | WindowSystemとplatform契約 |
| Diagnostics | 生成コード、操作、テレメトリー、各機能の診断 |
| Tools | ビルド工程、サンプルランチャー |

単体テストは値、通知、例外、所有権、解放などの契約を確認します。Graphics、Audio、Platformには環境依存のテストもあるため、対象projectのREADMEとFact属性の実行条件を確認してください。

SDKと依存ツールを[開発環境の手順](../docs/development-environment.md)で準備し、リポジトリルートから実行します。

```sh
# CPUカテゴリ。producerのcompileにはnative依存も必要です。
dotnet run --project build -c Release -- --target Test --host-only

# 変更したprojectを選択。
dotnet run --project build -c Release -- --target Test --project tests/Core/Lumyte.Signals.Tests

# .NETのみで実行できるprojectを直接実行。
dotnet test tests/Core/Lumyte.Signals.Tests/Lumyte.Signals.Tests.csproj -c Release
```

直接実行する初回checkoutでは、NuGet.configが参照する`artifacts/nuget`ディレクトリを先に作成してください。共通runnerの結果は`artifacts/test-results/`に保存します。直接実行時の`TestResults/`もGit管理外です。

## 実行可能ドキュメント

`Tools/Lumyte.Documentation.Tests`の一つに、Source Generator、サイト生成、Signals／Drawing2Dのhostと、
Markdownから生成するxUnitシナリオをまとめます。実行例assemblyはxUnitへ依存しません。
CIではカテゴリartifactに同梱したassemblyを実行します。

```sh
dotnet test tests/Tools/Lumyte.Documentation.Tests/Lumyte.Documentation.Tests.csproj -c Release
```

統合テストのビルドにはDrawing2D用のSlangが必要ですが、テスト本体でGPUは使いません。
Signalsの例・Wasm hostのビルド依存とは区別してください。
詳細は[ドキュメントテスト](Tools/Lumyte.Documentation.Tests/README.md)を参照してください。

## ベンチマークの動作確認

`Core/Lumyte.Signals.Benchmarks.Tests`は測定コードを参照し、各パラメーターの結果値、通知、購読解除、非同期処理の失効をxUnitで検証します。測定時間や割当量は合否に使いません。Signals本体の単体テストはBenchmarkDotNetへ依存しません。

```sh
dotnet test tests/Core/Lumyte.Signals.Benchmarks.Tests -c Release
dotnet run --project build -c Release -- --target TestSignals
```

`TestSignals`は本体の単体テスト、sample、ベンチマークの動作確認をまとめて実行します。`BenchmarkSignals`はその成功後に測定します。

## 統合・環境依存の検証

| 対象 | 配置・実行入口 |
| --- | --- |
| 実通信と診断UI | `Diagnostics/Lumyte.Diagnostics.IntegrationTests`、`TestDiagnosticsProcesses`、`TestDiagnosticsUi` |
| Audioの実行経路 | `Audio/Lumyte.Resources.Audio.IntegrationTests`、`Samples`、`TestAot` |
| GPU・ネイティブ描画 | 各Graphics projectのGPU／native Fact。必要なbackend・driverを準備 |
| Parley／Rust | [Parleyの手順](Graphics/Lumyte.Graphics.Text.Parley.Tests/README.md)、`TestText`、`TestRust` |
| Native window | `Platform/Lumyte.Platform.Tests`、Linux X11は`TestWindowing` |
| Browser | `TestBrowserContracts`、`TestBrowser`、`TestBrowserAudio` |
| NativeAOT | `*.AotSmoke`などを`TestAot`でpublish・実行 |

Node.jsのmock Browser契約は実Browserを起動せず、host側の`TestBrowserContracts`で一度実行します。Browser matrixには含めません。

Node.jsのBrowser契約テストは対象機能の`tests/`内に、診断galleryツールのNode.js／Pythonテストは対象スクリプトと同じ`tools/diagnostics/`にあります。実行条件と各targetの詳細は[共通ビルド手順](../build/README.md)を参照してください。

### CPUのメソッド単位並列実行

TestCpu --test-concurrency 4は同じclassのmethodも並列実行します。
projectは直列、同時method数はassemblyごとに最大4（指定範囲1–64）です。
明示的collection・assemblyの直列境界と、theoryデータ行の順序は維持します。
GPU/integrationはこのschedulerを使わずcollectionも直列化します。
[選択肢・移行と検証](../build/TASK-MIGRATION.md)を参照してください。

カテゴリprojectはpublish済みassemblyを順にVSTestへ渡し、assembly内の全caseを実行します。
`TestFilter`は明示的な診断用指定だけに使います。
project名のIntegrationTestsという文字列ではCPU並列を無効化しません。
