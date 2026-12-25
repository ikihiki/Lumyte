# モジュール別差分ビルドの移行案

[ADR-0005](../adr/0005-slnx-module-aware-build.md)の差分実行を既存の製品CIへ段階的に接続する作業分割である。ビルドモジュールと入口の使い方は[ビルドモジュール](../../modules/build/README.md)を参照する。

## 変更しないもの

既存のFallout、MSBuild、Cargo、Slangを維持する。製品のアセンブリ名とパッケージ名は、配置変更だけを理由に変更しない。既存ADRの本文・識別子・配置も保持する。

## 作業の順序

1. **入力と参照の棚卸し**: プロジェクト、構成、共有入力、既存の検証を列挙する。所属不明と未宣言入力を解消するまで対象を省略しない。
2. **定義の読込と境界検査**: ビルドモジュールと薄い起動用runnerを分離し、SDKによる準備と専用テストを確認する。独立した機能からモジュール`.slnx`を導入する。移行中は現在のパスを明示登録し、全体ビューと所属定義を区別する。標準ツールのProperties往復保存を先に検証する。
3. **計画だけの比較**: C#のPlanAffectedを追加し、現在の全体CIと並べて対象の理由を確認する。この段階では製品ビルドを減らさない。
4. **必要依存を含む選択ビルド**: Signalsなどの機能でBuildMissingを使う。出力と必要な検証を全体実行と比較する。
5. **成果物再利用**: 構成別の成果物と参照解決を実装する。RequirePrebuiltで未変更依存のコンパイルを禁止し、MSBuildとnativeの実行ログを照合する。
6. **特殊工程への接続**: Browser、AOT、native、シェーダー、実行文書の入力とpublishを接続する。CPU成功を他の環境の成功として扱わない。
7. **配置の移行**: モジュールごとに製品、テスト、サンプル、文書を移す。ProjectReference、import、サイト取り込み、配布資産、再コンパイル禁止の対象パスを更新する。
8. **CIの対象選択を切替**: C#の計画からワーカーへ工程を割り当てる。全体実行と比較できる入口は維持する。

## C#コードの責務

共通エンジンは`modules/build/`に置き、ルートの`build/`にはFalloutの薄い入口だけを残す。初期の公開窓口は`Lumyte.Build`一つとし、独立した拡張が必要になるまでAbstractionsやworker別DLLを追加しない。

```text
build/
  _build.csproj
  Build.Affected.cs                   # 引数・targetを公開窓口へ接続
modules/build/
  Build.slnx
  Directory.Build.props
  Directory.Build.targets
  src/Lumyte.Build/
    Planning/                         # 所属、Git差分、入力と依存、計画
    Execution/                        # 実行順、排他、キャンセル、worker
    Artifacts/                        # キー、保存、配置
    Cargo/                            # Item読込、入力収集、実行、出力
    CMake/                            # Item読込、入力収集、実行、出力
    MSBuild/Lumyte.Native.targets
  tests/
    Lumyte.Build.Tests/
    Lumyte.Build.IntegrationTests/
    Fixtures/
  docs/
```

起動用プロジェクトもBuild.slnxにToolとして所属させる。エンジンは製品DLLを参照せず、起動側はエンジンの公開窓口だけを参照する。ビルドモジュールへの製品用hookの自動importを遮断し、通常のSDKで自身を準備できることを先に確認する。

Git、MSBuild評価、キャッシュの読込、プロセス起動を分離し、固定した入力情報で計画ロジックをテストする。Fixturesと生成物は所属・製品探索から除外する。ビルドモジュールのテストは直接dotnet testで実行し、Falloutや差分計画の成功を前提にしない。

## RustとC++の移行

Cargo.tomlとCMakeLists.txtを各利用モジュールのnative配下へ移す。共有native資産を残す期間も利用者と入力を明示する。利用側csprojのLumyteCargoBuildとLumyteCMakeBuildから評価済み定義を読み取り、共通Workerで実行する。追加ファイルと環境はLumyteNativeInputとLumyteNativeEnvironment、成果物のcompile・link・配布用途はLumyteNativeOutputで明示する。

既存のParley、usvg、Wgpu、Direct3D12などを一般化した名前で置き換えるだけにしない。各経路の固定toolchain、外部ソース、patch、Browser SDK、環境制約、配布ライセンスを棚卸しする。対応する宣言・入力・出力が揃うまで、既存経路の保証を外さない。

CMakeではconfigureとbuild、Cargoでは通常のNativeとBrowser staticlibを分ける。MSBuildの共通targetsからnative単独工程へ接続し、直接buildと差分実行で実行ロジックを共有する。起動用runnerの準備とnative実行の排他を分け、製品ビルドへの再入を禁止する。

nativeのソース変更をC# compileへ一律伝播させない。生成binding、リンク、Runtimeのcopy、pack、publishをそれぞれの入力で選択する。未変更のC# DLLを復元しても、新しいnativeライブラリが配布と利用側テストに届くことを確認する。

## 検証の分割

計画ロジックには、ファイルの追加・削除・移動、参照の削除、条件付き参照、共有入力、設定変更を含むfixtureを用意する。対象の集合だけでなく選択理由も照合する。

MSBuild、Cargo、CMake連携は実際の小さなプロジェクト群で検証する。未変更依存を復元しても参照アセンブリや実行時資産が解決できること、許可していないコンパイルが失敗することを確認する。

実環境では既存の全体検証と比較する。共有Runnerが原因で対象範囲が広い場合はそのまま報告し、未分離の部分を差分計画から隠さない。

## 完了の判定

各工程は計画、成果物キー、実行ログを残す。設計の採用、選択ビルドの実装、成果物再利用、全環境の検証完了を別々に管理する。文書PRの取り込みだけで従来の全体CIを無効にしない。

## CPU CI の初期切替

PRでは`cpu-affected-linux-x64`が完全なGit履歴を取得し、PRのbase SHAと実際にcheckoutした`HEAD`（テスト対象のmerge commit）を`CiCpu`へ渡す。`dotnet build build -c Release`で起動用runnerを準備し、同じjobのエンジンArtifactStoreでCPU Verifyと必要依存のclosureをbuild/publish/testする。CPU対象が空の場合も含め、必要な処理がすべて成功した場合だけjobを成功とする。

CPU計画では構成別のbin/objを`artifacts/build/variants/`へ分離し、通常ビルドの出力先は変更しない。未対応adapterの`Unsupported`、`RequiresReplanning`、評価、restore、build、publish、testのエラーはすべて新経路の可視の失敗とし、自動フォールバックや自動再計画は行わない。root native/shader adapterはまだ未実装であり、現在の新CIはこの制限により明示的に失敗し得る。jobの無効化や失敗の隠蔽で成功扱いにしない。route fileとaffected/legacy mode出力は廃止した。

既存`cpu-linux-x64`は新jobとは独立して維持し、従来どおりresolve-ci-imagesとnative-build-linux-x64だけを前提として全CPU suiteを実行する。aggregateは既存CPUを含む他の全必須jobの成功を要求する。PRでは新CPU jobも成功が必須であり、push/mainと手動実行では新CPU jobのskipだけを許容する。failure、cancelled、必須jobのskipは成功扱いしない。依存制約の検証は両CPU jobから外し、独立した`architecture-linux-x64` jobでxUnitを実行する。`.slnx`による所属・公開境界と、評価済みProjectReferenceによるCPUテストの依存先制約を検証する。このjobはcheckoutとsetup-dotnetだけで準備し、イメージ解決・コンテナ・native環境初期化を使わない。Git差分や製品/nativeのビルド成功を前提にせず、PR・main・手動実行のすべてで集約ゲートの必須条件とする。

キャッシュは`artifacts/build/cache/entries`だけをrestore/saveし、receiptsはjobローカルに残す。キーはversion、OS/architecture、SDK指定、engine/toolchain入力hash、PR番号、テスト対象SHAを含み、同じPRの過去SHAを安定prefixで復元する。PRは専用namespaceとGitHubのref isolation内だけに保存し、trusted main共有キャッシュへ昇格しない。mainのwarm処理は今回追加していない。キャッシュ内容の検証エラーを握り潰してfallbackしない。

生成できた計画、実行ログ、TRX等は失敗時もartifactに残す。計画作成前に失敗した場合は計画ファイルを生成しない。今回の対象はCPU経路だけであり、native build producerはGPU、package、従来consumer用に引き続き全体build/publishを行う。そのためリポジトリ全体のnative compilation削減や全環境の移行完了は意味しない。ホスト上の構造・aggregate検証と実際のCI実行結果は区別して記録する。

## Git操作と計画器の分離

Git操作はFallout側の`build/GitBuildSource.cs`に集約する。refの解決、merge-base、base/headのスナップショット、削除・移動・作業ツリーを含む差分、入力一覧の取得とスナップショット解放を担当する。

`modules/build`の計画器は`IRepositorySource`経由の評価用ディレクトリと固定入力だけを使用する。実行器は同じsourceから現在のHEADと入力一覧を取得して再照合する。呼出し側がGit検証を渡し忘れた場合は、Git由来計画を実行する前に失敗させる。
