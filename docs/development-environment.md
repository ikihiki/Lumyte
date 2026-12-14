# 開発環境

Debian／Ubuntu 系 Linux（x64／arm64）で、mise を使って .NET SDK、GCC、CMake、Ninja、Slang、Vulkan、lavapipe、vcpkg を準備する。ツールの準備方針は[ADR-0003](adr/0003-development-environment.md)、ビルド工程は[ADR-0004](adr/0004-build-orchestration.md)を参照する。

Windows x64／ARM64 では PowerShell から同じ mise 設定を使用し、MSVC、Windows SDK、vcpkg、lavapipe を準備する。

## ビルドと検証の入口

ソフトウェアのビルド・テスト・publish・pack・検証は、公式構成の`build/_build.csproj`に集約する。
`.fallout/parameters.json`が共通パラメーターを保持し、CIとmiseも同じFallout targetを呼ぶ。
入口に必要なのは`global.json`に対応する.NET SDKで、Falloutのglobal installやPATH上のPythonは不要である。
compilerやSlang等の開発ツールは、以下の共通環境で準備する。

```sh
dotnet run --project build -c Release -- --target Compile
dotnet run --project build -c Release -- --target Test
dotnet run --project build -c Release -- --target Publish
dotnet run --project build -c Release -- --target Distribution --distribution-output packages
```

.NET、Cargo、Slang、CMakeは各工程のworkerとして使用する。
通常のC#プロジェクトを直接ビルドした場合も、MSBuild hookが共通runnerのParley leaf targetを呼ぶ。
システムPythonを必要とするworkerには、runnerが解決した専用interpreterを渡す。
対象project、configuration、取得するtoolchain、cacheと各targetは[共通ビルド手順](../build/README.md)を参照する。

## 単体テストの検証方針

単体テストは、JIT・tiered compilation・GC の実行状態を安定させるためのウォームアップを必要としない形にする。
メモリ割り当て量の差分やゼロ割り当てのしきい値ではなく、戻り値、状態遷移、参照 identity、再計算・通知・解放回数など、検証対象の契約を直接確認する。
その形に置き換えられない性能専用の検査は単体テストから削除し、性能測定はベンチマークで扱う。
ベンチマーク自体のウォームアップ設定や集計処理の契約テストは、この制限の対象外である。
キャッシュを作る初回操作、状態遷移、リソース寿命を検証するための処理は、JIT 安定化のためのウォームアップと区別する。

## Linux セットアップ

事前に利用可能な.NET 10 SDKを用意し、リポジトリルートから実行する。
初期設定のJSON読み取りは`build/Bootstrap/ReadMise.cs`を.NETで実行し、システムPythonを使用しない。
その後、miseがリポジトリで固定したSDKと開発ツールを準備する。

```bash
bash tools/setup/setup.sh
source tools/setup/activate.sh
mise run verify
```

セットアップは再実行できる。`mise.toml` に .NET SDK、CMake、Ninja、Slang のバージョン・取得元・チェックサムと vcpkg のコミットを定義し、`mise.lock` に従って導入する。GCC、pkg-config、lavapipe などの OS パッケージは APT で更新する。管理者権限または非対話 sudo がなければ、パッケージを `artifacts/dev-env/sysroot/` に展開する。非特権モードの前提は.NET 10 SDK、Bash、APT、ディストリビューションの公式鍵、dpkg-deb、curl、Git、GCC／G++である。

新しいシェルでは毎回 `source tools/setup/activate.sh` を実行する。保存済みファイルは再利用できるが、前のプロセスの環境変数は引き継がれるとは限らない。

有効化後は以下の mise コマンドを使用できる。

```bash
mise run setup                 # OS 依存とツールを含む再セットアップ
mise run setup-native          # vcpkg、Linux DXC、lavapipe ICD の準備
mise run setup-wasm            # 固定 workload-set の wasm-tools を導入
mise run test-wasm             # Wasm publish と browser WebGPU の検証
mise run verify                # 開発環境の機能検証
mise run check-native-format   # C/C++ の書式チェック
mise run format-native         # C/C++ の書式を修正
mise run check-markdown        # Markdown の lint
mise run format-markdown       # 自動修正可能な Markdown の違反を修正
mise exec -- dotnet --version  # 固定したツールで実行
mise exec -- slangc -version  # Slang コンパイラーのバージョンを確認
mise ls --current             # 使用するツールのバージョンを確認
```

Slang はシェーダー言語のコンパイラー `shader-slang/slang` の 2026.19 を使用する。Linux x64／arm64 は glibc 2.28 向けの公式アーカイブ、Windows x64／ARM64 は公式 ZIP を取得し、GitHub リリースが公開する SHA-256 digest で検証する。mise がアーカイブ内の `bin/` を PATH に追加するため、有効化後は `slangc` を使用できる。

Linux の DXIL 生成には `SetupDxc` target が DXC v1.8.2505.1 を導入する。x64 は公式アーカイブの SHA-256 を検証し、ARM64 は公式ソースの固定 commit から `dxcompiler`／`dxildll` のみをビルドする。`LUMYTE_ENV_ROOT/dxc/lib` を `LD_LIBRARY_PATH` に追加し、Slang のオンライン／オフライン両経路で使用する。初回の ARM64 セットアップにはコンパイル時間が必要だが、CI はライブラリーをキャッシュする。既存環境は `mise run setup-native` の後に再度 `source tools/setup/activate.sh` を実行する。環境検証では SPIR-V に加えて SM 6.6 DXIL の生成も確認する。

共通環境変数は `mise.toml` に定義し、OS ごとの有効化スクリプトが mise とコンパイラー環境を準備する。.NET、CMake、Ninja、Slang は HTTP backend を使用し、公式アーカイブを既知のチェックサムで検証する。mise のデータ・設定・キャッシュも `LUMYTE_ENV_ROOT/mise/` に保存し、書き込めないホームディレクトリに依存しない。

インストール先を変更する場合は、セットアップ時と有効化時の両方に同じ `LUMYTE_ENV_ROOT` を設定する。

```bash
export LUMYTE_ENV_ROOT=/path/to/writable/lumyte-env
bash tools/setup/setup.sh
source tools/setup/activate.sh
```

`LUMYTE_SETUP_ROOTLESS=1` を指定すると、sudo があってもローカル展開を使用する。初回セットアップと新しい vcpkg 依存の取得にはインターネット接続が必要になる。

## Windows セットアップ

Windows x64／Windows 11 ARM64 のネイティブな Windows PowerShell 5.1 または PowerShell 7 で、リポジトリルートから実行する。ARM64 では x64 エミュレーションのシェルを使用しない。

```powershell
.\tools\setup\setup.ps1
. .\tools\setup\activate.ps1 -RequireCompiler
mise run verify
```

Git、OS と同じアーキテクチャの MSVC コンパイラー、Windows SDK、VC++ ランタイムが不足する場合は、管理者として起動した PowerShell でセットアップする。既存の Visual Studio／Build Tools は再利用し、ARM64 では ARM64 用のコンポーネントを選ぶ。Git の自動導入には winget が必要。Microsoft インストーラーの署名を検証してから実行し、再起動が要求された場合は再起動後にセットアップを再実行する。組織の PowerShell 実行ポリシーにも従う。セットアップ後の smoke test は管理者権限のないシェルで実行する。Vulkan loader は管理者権限のプロセスでは lavapipe 選択用の環境変数を無視する。

.NET SDK、CMake、Ninja、Slang は mise の Windows x64／ARM64 用ロックに従って導入する。mise 自身も OS と同じアーキテクチャの実行ファイルを使用する。新しいシェルでは `. .\tools\setup\activate.ps1 -RequireCompiler` で MSVC のネイティブ開発環境と mise を有効化する。導入先を変更する場合は、セットアップと有効化の前に `$env:LUMYTE_ENV_ROOT` を同じ書き込み可能なパスに設定する。

Vulkan loader とヘッダーは vcpkg から取得するため、別途 Vulkan SDK を入れる必要はない。ターゲットとホストの triplet は x64 で `x64-windows-static`、ARM64 で `arm64-windows-static` を使用する。Native NuGet はそれぞれ `win-x64`／`win-arm64` に DLL を格納する。

lavapipe は x64 で `pal1000/mesa-dist-win` の MSVC 配布、ARM64 で同プロジェクトが案内する `mmozeiko/build-mesa` の ARM64 配布を使用する。どちらも固定版・SHA-256 で検証し、環境ディレクトリ内に展開する。7zip は固定コミットの vcpkg の検証済みツールを使う。GPU ドライバーの登録は変更しない。追加の HTTPS 接続先は Microsoft の `aka.ms` とそのリダイレクト先、winget の Git 配布先である。

GitHub Actions の Windows Server 2022 x64 でセットアップと smoke test が成功している。既存の MSVC／Windows SDK を再利用する経路を検証した。Microsoft インストーラーによるシステム依存の新規導入は未検証。

## devcontainer

Docker と VS Code の Dev Containers 拡張を用意し、このリポジトリを「Reopen in Container」で開く。

`.devcontainer/Dockerfile` は共通セットアップスクリプトを実行する。ツールは `/opt/lumyte` に保持し、非 root の `lumyte` ユーザーで開発する。mise の shims を PATH に登録する。コンテナ作成後はマウントされたリポジトリの設定を trust してセットアップを再確認し、`mise run verify` を実行する。GPU、X11、Wayland の転送は不要。

セットアップスクリプトや固定バージョンを変更した場合は、コンテナを再ビルドする。

TLS を終端するプロキシ環境では、管理者が提供する CA 証明書を Docker BuildKit の任意の secret `proxy-ca` として渡せる。例: `docker build --secret id=proxy-ca,src=/path/to/proxy-ca.crt -f .devcontainer/Dockerfile .`。証明書はコンテナの信頼ストアに登録する。通常の環境では指定不要で、TLS 検証は常に有効にする。

## Codex クラウド環境

環境設定のセットアップスクリプトでは、チェックアウトのルートに移動して共通スクリプトを呼び出す。チェックアウト位置が `/workspace/Lumyte` の場合は以下を使用する。

```bash
set -eu
cd /workspace/Lumyte
bash tools/setup/setup.sh
source tools/setup/activate.sh
mise run verify
```

タスク開始時には、既存のチェックアウトを使用し、`source tools/setup/activate.sh` でツールを有効化する。クラウドタスクはすでに隔離されているため、ユーザーから明示的に依頼されない限り Git worktree を追加しない。常駐サービスは不要。

必要な主な HTTPS 接続先は、ディストリビューションの APT ミラー、`builds.dotnet.microsoft.com`、`github.com`、`release-assets.githubusercontent.com`、`codeload.github.com`、NuGet の `api.nuget.org` と `globalcdn.nuget.org`。追加する vcpkg port によって取得元が増える場合がある。資格情報はこのセットアップには不要。

## GitHub Actions

`.github/workflows/composition.yml` は push、pull request、手動実行で Linux x64（`ubuntu-24.04`）、Linux aarch64（`ubuntu-24.04-arm`）、Windows x64（`windows-2022`）、Windows aarch64（`windows-11-arm`）を確認する。各ジョブはmiseセットアップ後に、Falloutの環境検証、`Compile`、`Test`を実行する。ビルドとテストの工程はローカルと共通で、対象solutionは`Lumyte.slnx`、configurationはReleaseを使う。先行ステップが失敗した場合は後続のビルド・テストを実行しない。他の構成の検証は継続する。テスト結果は構成ごとに TRX 形式の artifact として保存する。Linux x64 では追加でサンプル、パッケージ、書式も確認する。

GitHub の Windows runner は管理者権限で動くため、システム依存の導入後に一時的な通常ユーザーで smoke test を実行する。`tools/setup/ci-windows-smoke.ps1` がユーザーの作成、検証プロセスの待機、ユーザーの削除を担当する。このスクリプトは GitHub Actions 専用で、通常の開発環境では管理者権限のないシェルから `mise run verify` を使う。

## コードスタイル

ルートの`.editorconfig`と`Directory.Build.props`がエンジン・サンプル・テストの共通設定である。`build/`は公式のMSBuild stop filesで親の自動importを止め、runner自身に必要な設定を明示する。StyleCop.Analyzers は file-scoped namespace を扱える `1.2.0-beta.556` に固定し、公開 API の XML ドキュメントも検査する。

プライマリコンストラクターを利用できる型では優先して使用する。`.editorconfig` の `csharp_style_prefer_primary_constructors = true:error` と `dotnet_diagnostic.IDE0290.severity = error` で、対応する .NET アナライザーの診断をビルド時にエラーにする。StyleCopではなくIDE0290で検査する。公開する生成APIのアクセス制限や初期化手順を変えてまで変換するものではない。

開発環境を有効化して、対象プロジェクトの書式確認とビルドを実行する。

```bash
dotnet run --project build -c Release -- --target Quality --quality-scope managed
dotnet run --project build -c Release -- --target Compile
```

対象を絞る場合は、同じtargetへ`--project <project.csproj>`を渡す。
`CheckFormat`は復元済みのsolutionへdotnet formatを適用し、変更せずに検査する。コンパイラー・アナライザー・NuGet の警告は共通設定でエラーになる。`-warnaserror` は MSBuild タスクの警告もエラーにするために指定する。`mise run verify` でも同じ設定を一時プロジェクトにコピーし、書式確認と警告のエラー化を実行する。C++ の検証用ターゲットにも CMake の `COMPILE_WARNING_AS_ERROR` を設定する。

命名規則は `.editorconfig` の `dotnet_naming_style` と `dotnet_naming_rule` で定義する。`dotnet_diagnostic.IDE1006.severity = error` と共通の `EnforceCodeStyleInBuild` により、命名違反もビルド時にエラーになる。固定 SDK の .NET 10.0.401 で、private フィールドの `_` 不足と async メソッドの `Async` 不足がビルドと `dotnet format style` で検出されることを確認済み。

C/C++ の書式はルートの `.clang-format` に定義する。4 空白、LF、120 桁、波括弧の改行、制御文への波括弧追加、型側のポインター・参照記号を使用し、include の順序は保持する。整形後の差分は確認する。[clang-format の設定仕様](https://clang.llvm.org/docs/ClangFormatStyleOptions.html)を参照する。

```bash
mise run check-native-format   # 変更せずに検査。違反があれば失敗
mise run format-native         # 自動修正
mise exec -- clang-format --version
```

Windows も同じ mise タスクを使用する。Git 管理下と未追跡の C/C++ ソース・ヘッダーを対象とし、Git の無視対象である `artifacts/` や外部依存の生成物は走査しない。`mise run verify` と既存 CI でも書式を検査する。

clang-format 22.1.0 は [cpp-linter の standalone binaries](https://github.com/cpp-linter/clang-tools-static-binaries) の `2026.09.01-5fb8802d` リリースから取得し、GitHub 公開の各 asset の SHA-256 で検証する。mise の版指定は配布リリースの日付 `2026.09.01` であり、clang-format 自体の版とは異なる。Linux／Windows の x64／ARM64 の URL とチェックサムを `mise.toml` と `mise.lock` に固定する。

Markdown は [markdownlint-cli2](https://github.com/DavidAnson/markdownlint-cli2) 0.23.3 と Node.js 24.21.0 を mise で導入する。設定は `.markdownlint-cli2.jsonc`。既定のルールを有効にし、行長制限（MD013）を無効にする。同名見出し（MD024）は同じ親見出しの範囲で検査し、インライン HTML（MD033）は禁止する。リストは 2 空白でインデントし、コードブロックには言語を指定する。

```bash
mise run check-markdown
mise run format-markdown
```

隠しディレクトリを含む Markdown を検査する。Git の無視対象、`artifacts/`、`.git/`、`node_modules/` は除外する。チェックは違反があれば失敗する。自動修正できない違反は手動で直し、修正後は再度チェックする。リンク先の存在や文章の内容は検査しない。Linux／Windows の `mise run verify` と既存 CI でも lint を実行する。npm のキャッシュは環境ディレクトリの `npm-cache/` に置く。

`mise.lock` が参照する `.mise/locks/` の npm 依存ロックもリポジトリに保持する。devcontainer のセットアップにもこのディレクトリをコピーし、依存パッケージを固定して導入する。

## Native 依存とローカル NuGet

`VCPKG_ROOT`は固定コミットのvcpkgを指す。Nativeプロジェクトを追加する際はmanifestとCMakeのtargetを定義し、共通runnerからconfigure／buildを呼ぶ。Native smokeは次の入口で実行する。

```sh
dotnet run --project build -c Release -- --target Verify --verify-scope native
```

runnerはCMakeへvcpkgのtoolchainと対象tripletを渡す。非特権モードでは`LUMYTE_VULKAN_INCLUDE_DIR`と`LUMYTE_VULKAN_LIBRARY`も使用する。

ローカル NuGet フィードは `artifacts/nuget/`。ルートの `NuGet.config` に登録している。将来のエンジンパッケージの生成手順は、各プロジェクトの実装時に定義する。

## 検証内容

`mise run verify`は共通runnerの環境検証へ接続する。OS固有の有効化とWindowsの非特権起動を行うwrapperからも同じ工程を呼ぶ。C/C++の書式とMarkdownのlintを確認し、`NativeSmoke`が生成した検証用プロジェクトで次を確認する。

1. Slang で検証用 compute shader を SPIR-V にコンパイルし、生成物のサイズとマジックナンバーを確認する。
2. vcpkg で zlib を取得・ビルドし、CMake／Ninja で C++ 共有ライブラリを作る。
3. 共有ライブラリを `Lumyte.Setup.Smoke.Native` NuGet に格納し、ローカルフィードから C# プロジェクトへ復元する。
4. C# から P/Invoke で C++ を呼び、zlib の圧縮・復元結果を確認する。
5. lavapipe の CPU デバイスを選び、Vulkan キューにバッファ書き込みを送信し、読み戻した値を検証する。
6. Windows では Direct3D 12 の WARP デバイスを作成する。

検証用 NuGet はエンジンの製品パッケージではない。検証のたびに別のバージョンを生成してキャッシュによる誤判定を避ける。検証プロジェクトは終了時に削除し、ダウンロードキャッシュと生成した NuGet は `artifacts/` に保持する。

lavapipe の ICD は `LUMYTE_LAVAPIPE_ICD` に設定する。検証スクリプト内だけでドライバーを選択し、通常のシェルでは GPU のドライバー選択を変更しない。手動で CPU Vulkan を使う場合は次のように実行する。

```bash
VK_DRIVER_FILES="$LUMYTE_LAVAPIPE_ICD" vulkaninfo --summary
```

## バージョンの更新と対象外

配布ツールの更新では `mise.toml` のバージョン・各 OS／CPU 向け取得元とチェックサムを更新する。Slang は `shader-slang/slang` の公式リリースの SHA-256 digest を使用する。.NET は公式リリースメタデータの SHA-512 を使用し、`global.json` も同じ SDK バージョンに更新する。vcpkg は `mise.toml` の `vars.vcpkg_commit` を更新する。mise 自身の更新だけは `tools/setup/mise-bootstrap.json` のバージョンと公式 SHA-256 を更新する。

clang-format の更新では cpp-linter の配布リリース、実行ファイルの clang-format バージョン、4 プラットフォームの URL・SHA-256 を確認し、mise の版指定も配布日付に更新する。書式が変わる場合は `mise run format-native` の差分を確認する。

Markdown ツールの更新では、`mise.toml` の Node.js と `npm:markdownlint-cli2` の版を更新する。markdownlint-cli2 が要求する Node.js の版を確認し、ロックの再生成後に `mise run check-markdown` と `mise run format-markdown` の結果を確認する。

設定の更新後はロックを再生成し、セットアップと検証を行う。

```bash
mise lock --platform linux-x64 --platform linux-arm64 --platform windows-x64 --platform windows-arm64
mise run setup
mise run verify
```

Linux x64 は検証済み。Linux arm64 向けには取得元・チェックサムとロックを用意しているが、実機での実行検証は別途必要。

Windows の Mesa 更新は `mise.toml` の `vars.windows_mesa_version`、x64 用の `vars.windows_mesa_sha256`、ARM64 用の `vars.windows_mesa_arm64_sha256` を更新する。Windows x64 は GitHub Actions の Windows Server 2022 で、Vulkan の読み戻しと Direct3D 12 WARP を含む smoke test を検証済み。Windows ARM64 の検証結果は追加した Windows 11 ARM64 の CI で確認する。Browser の WebAssembly workload は以下の mise タスクで管理する。

## WebAssembly workload と CI

.NET workload は独立したツールではなく、mise が管理する SDK にインストールする追加機能です。現在の SDK／workload-set は `10.0.403` に固定します。Falloutの`SetupWasm`は`global.json`のSDK versionを読み、`dotnet workload install wasm-tools --version ...`を実行します。`mise.toml`の`vars.dotnet_workload_version`も同じ値に揃えます。workload の pack・manifest は mise の SDK インストール先に保存され、NuGet の取得には既存の環境内キャッシュを使います。`mise.lock` は各platformのSDK取得URLとchecksumを固定します。

SDK `10.0.403` は runtime／AOT compiler `10.0.14` を含み、[GHSA-p3jp-9v83-76w9](https://github.com/advisories/GHSA-p3jp-9v83-76w9)の修正版を使用します。`NuGetAudit`やwarnings-as-errorsは無効化しません。SDK更新時は`global.json`、`mise.toml`、`mise.lock`のversion・workload-set・四platformの公式SHA-512を同時に更新します。過去の検証・測定記録にある旧SDK番号は、その時点の環境として残します。

```bash
source tools/setup/activate.sh
mise run setup-wasm
CHROME=/usr/bin/google-chrome mise run test-wasm
```

`test-wasm`はFalloutの`Test --suite wasm`を呼び、Browserサンプルのtrimmed publishと実ブラウザー上の.NET／WebGPU検証を順に実行します。Parleyの文字組み・COLR v1・MSDF/MTSDFと、全28composite・gradient境界条件も同じBrowser検証で確認します。既にインストール済みの pack は再利用します。ローカルで Chromium の実行ファイル名が `chromium` の場合、`CHROME` の指定は不要です。

既存 CI の Linux x64 ジョブで同じタスクを実行し、出力ログをテスト結果 artifact に保存します。Browser CIはChrome for Testing 156.0.8078.47を固定し、同梱のSwiftShader libraryとICD manifestの存在を検査してから起動します。runnerの可変なsystem Chromeには依存しません。ANGLEとDawnの両方でSwiftShaderを明示選択する共通起動設定を使います。

CIの `LUMYTE_REQUIRE_SOFTWARE_WEBGPU=1` は、アプリが実際に取得した `GPUAdapter.info` のvendor・architecture・fallback属性を検証します。ANGLEのSystemInfo表示だけで認識成功とは扱いません。未取得・hardware・別backendは失敗であり、skipや自動retryで通しません。`BrowserDevice.CreateAsync` 自体のadapter要求や引数は変更しません。software rendererのcold起動を待てるよう、document navigationのCDP期限は60秒にしています。

ローカルでも同じ固定版を用意し、次のようにsoftware rendererを検証できます。

```bash
CHROME=/path/to/chrome-linux64/chrome LUMYTE_REQUIRE_SOFTWARE_WEBGPU=1 mise run test-wasm
```

Linux arm64／WindowsのCIジョブは通常のソリューションビルド・テストを実行し、Wasm workloadは導入しません。Windows verifierの既存backend選択は保持します。Linux x64のnative GPUテストは、Browserとは別に共通環境が準備したlavapipeを使用します。

SDK または workload を更新するときは、mise の SDK バージョン・チェックサム、`global.json`、workload-set の互換性を確認し、`vars.dotnet_workload_version` を更新します。CI で workload の導入、Wasm publish、実 WebGPU の実行が成功することを確認してください。

## Prebuilt成果物とSDKの配置

同一runのprebuilt成果物はSDKのバージョンを照合するが、SDKのインストール先は照合しない。
`global.json`の固定バージョンと各ジョブで実行する`dotnet --version`の検証は維持する。
workspaceとNuGet root、ソース、RID、OS／アーキテクチャ、ABIの一致条件は変更しない。
SDKパスを移動しても、workspaceやNuGetの絶対パスまで移動できるという意味ではない。
既存のsetup／activateは引き続きmiseのSDKを使うため、この変更だけではコンテナのSDKを自動選択しない。

Linuxでは、完全なSDKインストール先を次のように指定し、実際のSDK移動を検証できる。
ハーネスは専用一時ディレクトリにSDKをコピーし、ビルド後にそのコピーを別パスへ移動する。
元のSDKは変更せず、producer側パスが存在しない状態で成果物を展開してテストする。

```bash
LUMYTE_SMOKE_SDK_ROOT=/path/to/dotnet-sdk bash tools/ci/smoke-prebuilt.sh product
```

この検証はMemoryテストを対象とする。Wasm workload、AOT、GPU、ブラウザ、Windowsでの
SDK移動は別途検証する。SDKバージョンの一致だけで、これらの追加依存の一致は保証しない。
