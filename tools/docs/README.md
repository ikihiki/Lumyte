# .NETドキュメントサイト

サイト生成は`Lumyte.Documentation.Site`をdotnetで実行する。DocFX 2.82.0のmodernテンプレートで、目次・検索・構文強調・テーマ切替を生成する。
Markdigで実行例のマーカーとリンクを変換し、手元での検証用の節を識別する。旧npm／markdown-it／highlight.jsの生成処理は使用しない。
Markdownの正本と実行例はdocs/features以下に維持する。

```sh
dotnet run --project tools/docs/Lumyte.Documentation.Site -c Release -- --publish-browser
```

必要な.NET SDK、Wasm workload、Slang、DXCは[開発環境](../../docs/development-environment.md)で準備する。
サイト生成だけならNode/npmは不要。Wasm SDK内部のツールはdotnet publishが管理する。
--publish-browserは既存の固定publish先を空にしてから生成し、古いhash付きruntimeファイルを混在させない。
Nativeのテスト後にWasmを再生成する場合も、依存プロジェクトのビルドを省略しない。Parleyのライブラリ名など、ブラウザー向けのコンパイル設定が異なるため。
出力はartifacts/documentation-siteで、生成物はコミットしない。
--commitの指定がなければgitのHEADを使い、CIでは対象SHAを明示する。

## 対話実行

`kind=drawing2d`（通常はWebGPU）と `kind=signals`（テキストと操作ボタン）の明示ブロックに実行ボタンを追加する。
ページ内のプレビューは1つの.NET Wasmランタイムを共有する。別画面と専用アプリはそれぞれ単独で起動する。
各例に独立した C# の状態を持たせる。タッチ対応ブラウザーでは Playground と同じページ内で起動し、Shadow DOM で見本の HTML とスタイルを分離する。タッチ非対応ブラウザーでは従来の iframe を使う。WebGPUの描画例はGPUデバイスとRenderer2Dを共有するが、canvas、描画先、入力は共有しない。
描画操作はページ単位で順番に実行し、最後のWebGPUの描画例の停止時にデバイスも解放する。
Browser hostはSource Generatorが生成したfactoryを直接呼び、反射で探索しない。

モバイルブラウザーでのメモリ確保を抑えるため、ドキュメントの Browser ビルドでは Wasm の線形メモリ上限を既定で 256 MiB とする。

描画プレビューの入力と状態はC#で処理し、通常はLumyte Renderer2D／WebGPUでsRGBターゲットへ描画する。
Browser hostはGPUCanvasContextからsurface／swapchainを作り、取得したCanvas textureへGPU描画パスで提示する。
Renderer2DのsRGBターゲットはGPU上で保持し、表示パスで一度だけsRGBへencodeする。
CPU readback・GetPixels・ImageData・Canvas2Dへの転送は行わない。
Canvasの取得は非同期の描画準備が完了した後に行い、取得からsubmit／presentまではawaitで処理を中断しない。
これはGPU上の中間ターゲットを使用する構成であり、単一パス・zero-copy・性能測定の保証ではない。

raw HTMLは実行せず、既知の専用コメントだけを埋め込みへ変換する。
リンクは公開対象ページへ向け、その他はコミット固定のGitHubへ向ける。
C#フェンスの本文はリンク変換の対象にせず、コード文字列を維持する。

## 検証

```sh
dotnet test tests/Tools/Lumyte.Documentation.Tests/Lumyte.Documentation.Tests.csproj -c Release
dotnet test tests/Tools/Lumyte.Documentation.Tests/Lumyte.Documentation.Tests.Integration.csproj -c Release
npm ci --ignore-scripts --prefix tools/docs/browser-tests
node tools/docs/deploy/validate.mjs artifacts/documentation-site
xvfb-run -a node tools/docs/browser-tests/verify.mjs artifacts/documentation-site --capture-previews
```

CIでは、Native の CPU・統合テストをサイト生成・Browser 検証と別ジョブで並列実行する。
共有する依存プロジェクトの出力を Native／Browser が上書きしないよう、別ワークスペースを使う。
Native テストは `dotnet build tools/docs/Documentation.Tests.slnx -c Release` で両方を一括ビルドし、
各プロジェクトを `dotnet test -c Release --no-build --no-restore` で実行する。
新しいコミットが来た場合は古い CI をキャンセルする。公開と検証の関係は次のとおり。

- PR の `Documentation site` は静的検査・全ガイドのリンク検査・初期画像・実際の Wasm の起動確認（WebGPU の矩形の画素、GPU なしのカウンター操作）に成功するとプレビューを渡す。上のコマンドの末尾に `--preview-only` を付けて再現する。
- 別の `Documentation checks` は Native のテストを並行して進め、同じ PR の head SHA で成功した `documentation-site` 成果物を読み取る。静的検査で CSP を再設定し、ページの SHA を照合する。`--capture-previews --reuse-previews` を使い、画像を上書きせず全操作を検査する。成果物がない場合、古い版への代替はしない。マージ前に両 workflow を確認する。
- main は毎回再ビルドして初期画像も再生成する。標準の Browser 全件検査と、再利用可能な workflow で呼び出した Native 両テストの成功を待ってから公開する。CI での検証用スクリーンショットのアップロードは失敗時だけ。

PR では固定された Browser 環境の digest と、エンジン・フォント・生成器・実行コードなどの入力が一致したときだけ、公開用 Wasm ホストとガイドごとの `controls.json`／`previews.json` をまとめて再利用する。
コードフェンス・マーカー・その行位置はキーに含むため、本文の修正でもコードの行が移動すれば再ビルドになる。
部分一致の復元はしない。欠落や破損を検出した場合はビルドし直し、対象ページの構成や実行時の部品定義・例 ID と一致しない画像は公開しない。
HTML・リンク・目次・検索・SHA は毎回生成する。キャッシュ検査は `python3 -m unittest discover -s tools/ci -p test_documentation_workflow.py` で実行する。

Nodeはここではブラウザー検証とCloudflare配信のために使い、サイトを生成しない。
Browser検証はChromeと既存のsoftware WebGPU設定を使い、CSPを有効にした状態で、
実画素・ポインター・クリック・キーボード・独立したリセット・内部の資源解放を確認する。

`--capture-previews` は、公開するWasmで描画例の初期フレームを実行し、Chromeのスクリーンショットを各ガイドの `previews.json` に保存する。
ガイドはそのページ分だけ取得し、起動完了まで静止画と明記して表示する。値だけの例では画像を作らない。
.NETだけで生成した場合や画像がない場合も、説明文から「実行」できる。
CHROMEでChrome実行ファイルを指定でき、証拠をartifacts/documentation-browser-testsへ保存する。

Cloudflareの設定と初回導入条件は[公開ガイド](../../docs/site/cloudflare-pages.md)を参照する。
公開検査はmainのコードを使うため、JS／Wasmに対応した検査・CSPを先にmainへ導入してから対話サイトを公開する。

## DocFX

既存のdotnetコマンドが固定バージョンのローカルDocFXツールを復元・実行するため、グローバルCLIインストールやNodeによるサイト生成は不要。
バージョンの正本はtools/docs/docfx/dotnet-tools.json。初回はNuGetへの接続が必要。
正本はdocs以下のMarkdown。artifacts/documentation-docfxに安全化した入力・toc.yml・設定を生成し、
DocFXがartifacts/documentation-siteへ出力する。利用ガイドのURLはソース配置から分離する。
modern標準のpublic/main.js・main.cssだけを上書きし、レイアウトは複製しない。
テーマ初期化のinline scriptはビルド後に同一originの外部JSへ移し、script-srcのunsafe-inlineは許可しない。
フォント・ロゴ用の静的拡張子とfont-src self data:（DocFXの埋め込みアンカーフォント）を公開検査で許可するため、この検査の変更もmainへの導入が必要。
APIリファレンス生成は今回の移行には含めない。

実行枠のHTMLをMarkdownへ差し込むときは、前後に空行を置く。
sectionのようなHTMLブロックは終了タグだけではMarkdownの解析へ戻らず、直後のC#フェンスを本文として取り込むため。
Browser検証ではSignalsと2Dの各C#ブロックのDOM textContentを正本のフェンス本文と比較する。

## 実行例カード

実行例はReactドキュメントのサンプルを参考に、ファイル名・コピー・折りたたみを持つ読み取り専用コードと、
実行／リセット／停止・単独表示を持つプレビューを一枚のカードへまとめる。
これはブラウザー内C#エディターではなく、Markdownを正本とする既存のコンパイル済み実行例を表示するUI。
JavaScript無効時は、通常のコードブロックと説明をそのまま読める。
プレビューが表示領域の200px以内に入ると、空き時間にランタイムだけを先読みする。
タッチ端末、通信節約モード、低速回線、非表示タブ、WebGPU非対応で描画例しかないページでは先読みしない。
例の作成とGPUの初期化は「実行」まで行わない。コードの開閉でも見本や実行中の状態を作り直さない。

カードの「リセット」は表示領域を残したままその例だけ作り直す。
「停止」は見本の終了処理を待ってから表示領域を取り除く。ページ離脱時も解放する（戻る・進むキャッシュへの退避を除く）。

### 2D 描画の Playground

[線の太さ・線端・接合](../../docs/features/graphics/drawing2d/strokes.md)を最小の雛形にする。UI の属性を参照する部品見本とは異なり、描画は最初の `kind=drawing2d` の C# に書いた変数から編集欄を作る。任意の C# をブラウザーでコンパイルしない。

1. `docs/features/graphics/drawing2d/<slug>.md` に `## Playground` と操作説明を 1 段落、その下に独立した実行例と `lumyte:verify` を書く。このディレクトリは共有 props から登録される。`shapes.md` は独立した入力の教材として別に登録し、実行例のない `text-quality.md` は除外する。`ui/map-view.md` は UI の章から同じ描画用 Playground を使うため個別に登録する。Playground から実行例までに別の見出しを挟まない。掲載した C# は JavaScript が利用できない場合にも読めるように残し、初期化に成功した場合は同じ位置に編集欄と同期するコードだけを表示する。
2. using の後は編集する初期値を 1 変数ずつ型付きで宣言する。対応するのは `int`、`float`、`bool`、`string`、`SRgba<float>` と `Lumyte.Graphics.Drawing2D` / `Lumyte.Graphics.Text.Parley` の列挙型。初期値は単独で評価できるリテラル、列挙値、色の生成式を使う。日本語名と数値の範囲は `Assets/playground.js` の `hints` と `limits` に足す。
3. 初期化が必要な場合、最後の編集用変数の後に `var` で始まる準備処理を置く。フォントを用意して `dispose:`、または画像を用意して `texture:` を渡した見本では、この部分は「プレビュー全体」にのみ入る。画像を使う例の CPU 検証は `example.Texture.Pixels` と入力状態、GPU 上の描画結果は Chrome 検証で確認する。次に `void Draw(Canvas2D canvas)` の本体を書き、操作回数など描画に不要な変数は関数の後に宣言する。最後は `return new DrawingExample2D(record: Draw, ...)` で終える。`ControlsGenerator.Drawing.cs` が編集値と C# の変数を接続し、「描画のみ」には宣言と関数の中身、「プレビュー全体」には実行例全体を出力する。入力で値を変える場合も同じ変数を使う。
4. `SiteNavigation` の該当グループ、基本図形か文字システムの目次、サンプル一覧から案内する。`Assets/drawing-terms.js` に命令名と利用目的の両方を入れ、目次の絞り込みと検索で共用する。`drawing-guides.mjs` に変更する変数と期待する C# リテラルを追加する。`--capture-previews` で得た `controls.json` の最初の画像を一覧・編集欄で共有する。画面の操作、コードの更新、リセット前後の一致と WebGPU なしでの編集を検査する。変更後のコピー用コードは `artifacts/documentation-browser-tests/drawing-sources.json` で確認できる。

SVG と 2 種類の地図は `VectorShape.Supports` で選び、WebGPU がないブラウザーでも操作可能にする。教材の SVG は usvg の Wasm 版で解析する。地図は `PreviewMap` が同梱 MVT を読み込み、`PrepareAsync` を待ってから初期画面を描く。パスとクリップは C# の記録から取得し、初期画像・操作時ともにブラウザーの Canvas で表示する。対象は単色の塗りと線に限定し、外部 SVG や地図サービスを読み込まない。追加時は `capture-previews.mjs` と `drawing-guides.mjs` を一緒に更新する。

### 部品の Playground

部品ページの右上にある Playground または `#playground` から、見本とは独立したプレビューを編集する。
Controls の「API 既定値」は引数を省いた場合の値。行ごと、または全体のリセットでは**見本の初期値**に戻す。
たとえば Switch の `isOn` の既定値は false だが、見本では true から始まる。
「変更のみ」もこの初期値との比較。引数名・型・日本語の別名で絞り込める。

「部品のみ」は現在の外観を作る式、「プレビュー全体」はドキュメントの `UiPreview` を使う C# 実行例の本文。
ブラウザーで任意の C# は実行しない。最初の変更またはクリックで既存の Wasm ランタイムに描画セッションを開き、
値と座標だけを渡す。WebGPU 非対応時も Controls とコピーは使える。状態管理やイベント配線は UI ガイドで扱う。

#### Controls の生成と検証

1. Runner の UI プレビューに登録した `docs/features/ui/components/<slug>.md` に
   `## Playground` と、どの引数で何を変えられるかを示す説明を 1 行追加する。
   最初の `kind=drawing2d` の例で、対象のファクトリーを名前付き引数で呼び出す（例：`switch.md`）。
   `ListBox<string>` のようなジェネリック型では、型引数を明示する。
2. [ControlsGenerator](../markdown/Lumyte.Documentation.Generators/ControlsGenerator.cs) が Browser ビルド時に
   `[Composable]` の型と継承元の `[ComposeParameter]` を読み、型・既定値・見本の初期値・列挙値・
   描画用の引数・コピー用のテンプレートを生成する。複数の同種の部品があれば最初の 1 個が対象。
   真偽値・文字列・数値・列挙型・色のほか、`SliderRange` の両端、`Vector2` の寸法、ツリーの展開キーを編集できる。
   文字列リテラルの項目と恒等キー、またはキー付きの子がある場合は `selectedKey` を選択式にする。
   `required` は「必須」と表示し、サービス、イベントや未対応の複合型は参照専用とする。
   `Assets/playground.js` には表示範囲や関連する値の補正だけを置き、部品ごとに引数一覧を複製しない。
3. 親やホストが必要な場合、または合成した内容も編集する場合は、Runner の `Host/Browser/Drawing2D/<slug>.story` に別の見本を置く。
   例：`button.story` のラベルやアイコンは Button の API ではないため「見本のコンテンツ」に分ける。
   `*.story` は同名の Markdown の見本より優先し、通常の実行例がないページでも単独で使える。
   例：`tab-item.story` は親の中の先頭の部品、`combo-box.story` は別サーフェスに開く選択肢も含めて試せる。
   `Story.Text` などは生成時に置換する記法で、公開 API には追加しない。
4. Wasm とサイトを再生成し、ブラウザー検証を `--capture-previews` 付きで実行する。
   カタログの各ページに対応する `playground:<slug>` を起動し、初期画像と引数情報を同じ Wasm から
   `controls.json` に出力する。通常の見本とは独立しており、専用の構成でも正しい初期状態が表示される。
   撮影工程を省いたローカルビルドでは「Controls を開く」で Wasm から直接取得する。
   新しい型の追加時は `verifyPlayground` で入力・描画・C# 出力と初期値への復帰を確認する。

### ページ内の文字描画を検証する

.NET 10.0.14 の Chrome / SwiftShader で、商品一覧と詳細の往復を続けると背景は残っても文字が欠けるため、ページ内の共有プレビュー用 `preview-runtime.js` だけで Jiterpreter のトレースを無効にしている。専用アプリの起動設定は変えない。SDK 更新後にこの回避策を外す場合は、`verify.mjs` の往復テストで選択・在庫表示・文字の画素が保たれることを確認し、初回描画と反復操作の時間も比較する。

### 起動時間を比較する

- 同じChrome・GPU・配信設定で、毎回新しいブラウザーコンテキストを使い、`/guides/ui/concepts/state/` を開く。
- 「保存」の「実行」から、子の `#status[data-result=ready]` が成立し、親のボタンが有効になった次の描画フレームまでを測る。静止画の表示は含めない。
- 先読みなし（通信節約設定を有効化）と先読み完了後は分ける。同じ例のリセット、同じページの「送信」例の初回実行も別々に記録する。
- 各条件で3回以上測り、中央値と環境を併記する。転送量は親と子のResource Timingにある `/_framework/` の `transferSize` の合計で比較する。圧縮とキャッシュの条件を揃える。
- WebGPUで待ち時間が長い場合は、.NET初期化と初回の描画コマンド送信から完了通知までを分ける。後者にはドライバーのコンパイル等も含まれ、純粋なGPU実行時間ではない。

ブラウザー向けDrawing2DにはWGSLだけを含め、ネイティブ向けとは出力先を分ける。
単色で複雑なクリップを使わない輪郭には専用パイプラインを使い、その他は従来の経路で描画する。

WebGPU を使う例の Browser 検証では GPUCanvasContext.configure／getCurrentTexture を監査し、Canvas2Dの取得とcopyTextureToBufferを禁止した状態で実画素を検査する。

LinuxのCanvas提示検証はXvfb（xauthを含む）と--enable-gpuを使い、Vulkan surfaceを無効化しない。
Dawnの描画が成功してもheadless compositorが白画面を返す構成を成功扱いしない。
CIの既存imageにはnative runtimeのXvfbを使い、host fallbackではinstall-ci-runtime.sh nativeで準備する。

## Signalsの入門ページ

Signalsは一つのページに値・導出・購読・Batch・寿命の5例をまとめる。
kind=signalsのコードをSource Generatorで独立したfactoryへ変換し、明示的なlumyte:verifyブロックだけをxUnitから実行する。
単一RunnerのBrowser構成にSignalsと描画の両方を収録する。Signals例の実行自体にはGPUが不要。
サイトの--publish-browserは同じcsprojを一度publishする。既存の成果物を渡す場合は--browser-rootに共有wwwrootを指定する。
--signals-browser-rootは以前の成果物との互換入力に限り、新しい独立Wasmプロジェクトは作らない。
DocumentationのテストはCPUと統合の2プロジェクトで、テストをビルドする際はDrawing2DのSlang依存も必要。

```sh
dotnet test tests/Tools/Lumyte.Documentation.Tests/Lumyte.Documentation.Tests.csproj -c Release
dotnet test tests/Tools/Lumyte.Documentation.Tests/Lumyte.Documentation.Tests.Integration.csproj -c Release
dotnet publish samples/Lumyte.Documentation.Runner -c Release -m:1 -p:LumyteSamplePlatform=Browser
```

`browser-tests/touch-previews.mjs` ではタッチ入力を送り、実行ボタン・部品の見本・Playground の画像・数値編集から、ページの再読み込みや iframe の追加なしで起動できることを確認する。
Browser検証はnavigator.gpuを利用できないiframeで5つのSignalシナリオを実行し、本文コードの原文一致も検査する。
型・メンバーの詳細はsrc/Core/Lumyte.SignalsのXMLコメントとREADMEに残し、利用者向けの文章を生成器の説明で埋めない。

## プロジェクトの境界

Documentationの.NETテストはtests/Tools/Lumyte.Documentation.TestsのCPUと統合の2プロジェクトで実行する。
サンプル用csprojはLumyte.Documentation.Runnerだけにする。Native／Browser／Aot／検証用Helper・Probeを構成プロパティで選び、入力文書と生成catalogを共有する。
Wasmも単一publishで作り、各ページが同じ_frameworkを使う。各プレビューの処理は `drawing2d/preview.js` または `signals/preview.js` にまとめ、別画面・iframe・ページ内で共用する。

## 利用者向けページの書き方

機能ページは「短い説明 → 実行例 → 固有の注意点」の順にします。
ビルド手順やhostの実装説明は本文で繰り返さず、この文書と各プロジェクトのREADMEへ集約します。
`lumyte:verify`のC#は自動テストの正本として残し、サイトでは「検証コード」に折りたたみます。
Signalsの例はSignalをローカル変数で使い、`preview.Text`／`preview.Button`で直接表示・操作へつなぎます。
`preview.Own(effect)`は購読の破棄、`preview.Output(() => history)`はログ表示に使います。
`preview`は生成器が用意する表示接続先です。モデルクラスや戻り値のラッパーは不要です。
検証コードは同じスコープのSignalを直接更新・検証し、人が操作したプレビューとは状態を共有しません。

Signalsを含む文書の検証は、次の2プロジェクトで実行します。Drawing2DのビルドにはSlangが必要です。

```sh
dotnet test tests/Tools/Lumyte.Documentation.Tests/Lumyte.Documentation.Tests.csproj -c Release
dotnet test tests/Tools/Lumyte.Documentation.Tests/Lumyte.Documentation.Tests.Integration.csproj -c Release
```

## X/Yチャートの利用ガイド

[チャートの利用ガイド](../../docs/features/ui/charts/line-chart.md)は、最初の折れ線、欠測と点順序、Wrapと共有Signalの3例を公開する。
既存のkind=drawing2dを単一Documentation.RunnerのNative／Browser構成へ登録し、ページ専用のプロジェクトは増やさない。
MarkdownをRunnerとDocumentation.TestsのAdditionalFilesへ登録し、サイトの自動目次へ載せる。
CPUの検証は `dotnet run --project samples/Lumyte.Documentation.Runner -- --id features/ui/charts/line-chart.md#shared-dashboard --verify` で同じ生成コードを呼ぶ。
ブラウザーはUiSurface.Recordの描画を表示し、Scene Viewportの仮想化の画素検証とは区別する。

## 情報構造とURL

- `/`：目的別の入口。正本は`docs/README.md`。
- `/guides/`：利用ガイドの入口。正本は`docs/guides.md`。
- `/guides/<機能>/`：機能別の目次。検出したページから生成する。
- `/guides/<機能>/overview/`：既存の機能READMEの本文。
- `/guides/<機能>/<トピック>/`：個別の利用ガイド。サブフォルダーも維持する。
- `/samples/`：操作と実行環境から探すサンプル一覧。末尾にローカルの実行IDも掲載する。
- `/development/`と`/design/`：開発手順と設計記録への入口。詳細文書はコミット固定のGitHubへ案内する。

分類名・順序・各ページの区分は`SiteNavigation`で定義する。
UI は `SiteNavigation._uiSections`、それ以外の機能は `_guideSections` にページ、目的、読む順を記載する。未分類のページも各目次の末尾に表示する。
機能名以外の言葉でも探せるよう、`Assets/search-worker.js` の `guideTerms` に利用目的を追加する。該当する検索語で最初のリンクが正しいページを指すことを `browser-tests/verify.mjs` で確認する。
未知の機能フォルダーも末尾に自動掲載し、文書追加だけで目次から漏れないようにする。
Signalsへ統合済みの旧入門ページは目次や検索結果に重複掲載しないが、既存リンクからは引き続き読める。
公開前のブラウザーテストは `browser-tests/guide-links.mjs` で生成済みの本文リンク・見出し、GitHub を指す相対リンクのリポジトリ内のパス、実行例のあるページとサンプル一覧の対応を検査する。リポジトリのルートから実行する。

旧`/features/`のURLは、サイト生成後に静的な移転案内を作る。
同一originの外部スクリプトで新URLへ移動し、クエリーとアンカーを引き継ぐ。
JavaScript無効時は新ページへのリンクを表示する。HTTP 301ではない。
Cloudflareの`_redirects`やWorkerは追加せず、既存の公開検査とCSPを維持する。
旧ページをDocFXの入力に含めないため、サイト内検索は新URLだけを返す。

Markdownの配置と対話例ID（`features/...md#example`）は変更しない。
URL変更に合わせて実行例を複製したり、Wasmのcatalogを別途作ったりしない。
`functions`は公開先で予約されるため、UIの関数コンポーネントは`function-components`を使う。

## 単独で動く例を追加する

1. 最初に目的・操作・結果を書く。前の例の変数、外部の設定、非公開の補助型に依存させない。
2. WebGPU不要なら `kind=signals` の `preview.Text` と `preview.Button` を使う。UIなら `kind=drawing2d` で `UiPreview.Show(() => ...)` にUIツリーを返す。[最初のボタン](../../docs/features/ui/getting-started.md)を最小例にする。クリックは論理座標の `UiPointerInput` として配送する。長押しやIMEの実行環境ではない。
3. 各カードの直後に独立した `lumyte:verify` を置く。ローカルの既存例がある場合は `## 手元での実行と検証` 以降に残す。サイト上ではこの見出しから末尾までを折りたたむ。
4. 追加したMarkdownをRunnerのNative.targets、Browser.targets、テストの共通propsに登録する。ローカル専用の宣言や通常の実行例が同居する場合、Browser.targetsでは `LumyteDocumentationPreviewsOnly="true"` にしてカードだけをコンパイルする。Aot／Probe／Helperにはカードを含めない。
5. 専用画面が必要な例はRunnerの `wwwroot/<分野>/<例>/index.html` へMarkdownの相対リンクを張る。サイトでは `/interactive/` 配下に解決する。音声開始のように利用者の操作が必要なら明記する。
6. [サンプル一覧](../../docs/samples.md)から案内し、Runnerの `--list` と `--verify`、生成サイトの操作結果を確認する。実行IDはソースのパスとマーカーの組で、プレビューの種類は生成カタログで決まる。既存のSignals・2D・チャートの単独URLは `kind` がなくても開ける。

### オーディオ Playground

[最初の効果音](../../docs/features/audio/lessons/first.md) をひな形に、`docs/features/audio/lessons/<slug>.md` に `kind=signals` の実行例を 1 件置く。音源には同梱の `LessonSounds` の PCM を使い、外部素材や自動再生に依存させない。

- 再生処理は `preview.Audio.Connect` の中に置く。`Keep` で Clip、`Track` で Voice を登録すると、終了時に登録の逆順で解放される。再生を伴う操作だけを `PlayButton` にし、クリックから出力を再開する。停止や一時停止は `preview.Button` でよい。
- 編集可能な値は `int music = 50;` のような独立した初期値にし、`Slider(nameof(music), ...)` で同名の変数に結び付ける。初期化時にも変更処理が走る。スライダー、掲載コード、コピー結果、リセット後の値を照合する。
- `lumyte:verify` は出力デバイスなしで実行するため、音源データや計算式を検証する。Web Audio での再生・状態遷移・解放は `browser-tests/audio-guides.mjs` で、タッチ端末の直接起動は `touch-previews.mjs` で確認する。ヘッドレス検証は実機のスピーカーから聞こえる音までは保証しない。
- 目次と検索は `SiteNavigation.cs` と `Assets/audio-terms.js`、サンプル一覧は `docs/samples.md` で更新する。

### 入力 Playground

`docs/features/input/*.md` は Native、Browser、掲載コードのテストで共有する。`kind=signals` を使い、操作と `lumyte:verify` の両方で同じ `preview.Input` に入力を渡す。検証では `pad.Send("J", 1)`、`pad.Step(500)`、`pad.Send("J")` のように時刻を制御する。手の速さには依存させない。

- `pad.Listen` で順序付きの入力列と時刻を受け取る。`pad.Connect` は見本専用で `game` の有効化、`ActionSystem.Advance`、履歴、終了時の解放をまとめる。実機と仮想キーは `signals/input.js` で同じ記録に変換し、認識・補正は C# に置く。操作欄外のキーを記録しない。
- 設定を編集できる例は `int windowMs = 500;` のように初期値を 1 か所に置き、`pad.Slider(nameof(windowMs), ... )` で変数名を渡す。リセットと停止で初期値に戻す。自由な C# を受け付ける機能ではない。
- `SiteNavigation.cs`、`input-terms.js`、入力の目次・サンプル一覧、`browser-tests/input-guides.mjs` の操作と期待値を一緒に更新する。WebGPU なしの実行、初回の値、操作、掲載コードとの一致、リセットを確認する。タッチ操作は `touch-previews.mjs` で直接起動を確認する。

### 時間で動く 2D の例

[コインラン](../../docs/features/game/README.md)のように、`DrawingExample2D` の `advance` に方向と経過秒数を受け取る更新処理を渡し、`playing` で次のフレームが必要かを返す。停止中は描画を続けず、ポインターやキーの入力で再開する。描画処理 `record` 自体では時間を進めない。
操作の結果は `caption` で表示し、`lumyte:verify` では経過秒数を明示して再現する。キーボード操作、実際の画素、再生後の状態は `browser-tests/engine-guides.mjs` でも確かめる。

[アニメーションプレイヤー](../../docs/features/animation/player.md)のように、有限の再生時間を持つ例だけ `timeline: new DrawingTimeline(...)` を指定する。現在位置は C# のサンプル時刻を秒で返し、シークでは停止と値の再評価を一緒に行う。再生速度は C# 側で 1 回だけ適用する。描画面のクリックと操作欄の再生ボタンは同じ `click` を呼ぶ。ゲームはタイムラインを指定せず、矢印キーを移動に使えるようにする。

同じ時刻で 2 通りの動きを比べるには [キーフレームの例](../../docs/features/animation/keyframes.md) を参照。`MotionPreview.Create` へ長さ・初期時刻（0 秒）・切り替え名と、値を求める `Sample`、描画の `Draw`、表示用の説明を渡す。0 秒で停止した状態から始め、違いの見える時刻は本文で指定する。検証でもその時刻にシークしてから切り替え、現在位置が変わらないことを確かめる。`lumyte:verify` では切り替え前後・再生・終端の結果を確認する。イベントや状態遷移はシークではなく、`kind=signals` のボタンで `ManualClock` を進める。

`features/animation/` のタイムライン付き描画例では、タッチ端末は最初から、ほかの端末は WebGPU を初期化できない場合に SVG を使う。同じ C# の `Record()` から単色の `FillCircle`、`FillRect`、`FillRoundedRect` を記録順に表示し、補間や時間の計算を JS に複製しない。これ以外の命令、変換やクリップを加える場合は `MotionShape` と `drawing2d/motion.js` も拡張し、両方の表示で再生・シーク・リセットを確認する。

アニメーションの追加時は `SiteNavigation.cs` と `Assets/animation-terms.js` に用途と API 名を登録する。描画例は `Assets/catalog.js` の `motionPosters` にも追加し、初期画像と実行 ID の対応を `browser-tests/animation-guides.mjs` で確認する。

### UI の学習ページと演習

- チュートリアルでは、まず完成した画面と試す操作を示す。各段階は前のコードに依存させず、実行時に状態を作る。実行例を追加したら `tools/markdown/Documentation.UiExamples.props` に登録し、操作後の結果も検証する。
- 補助クラスなどの長い定義は、要点を本文で説明してから `<!-- docs:source -->` と `<!-- docs:end -->` で囲む。`lumyte:declarations` は C# の直前に残す。
- 演習の問いは本文に残し、ヒントの直前に `<!-- docs:hint -->`、解答の直前に `<!-- docs:answer -->`、解答の末尾に `<!-- docs:end -->` をそれぞれ独立した行に置く。空行で段落を区切り、入れ子にしない。ヒントを読んでも解答は閉じたままになる。
- 解答内にも通常の実行例と検証を置ける。完成例へのリンクは `products.md#example-products-detail` のようにファイル名と例の ID を指定する。サイトではリンク先の解答を開き、実行を開始するかは読者に任せる。

## UIカタログと検索を更新する

1. `docs/features/ui/components/` に部品別の Markdown を置く。タイトルは「UI：日本語名（FactoryName）」とする。見出し直下には用途を、各見本の上には「どの引数で何を変えるか」を一文で書く。主な引数と既定値、キー操作、制約、操作例へのリンクも示す。スロットやホストが必要なときは単独の部品として動作すると誤解させない。
2. `components.md` の見本一覧と `api.md` の索引、`SiteNavigation.cs` の該当グループに追加する。`Assets/catalog.js` の模式図は静的な案内であり、Wasm をロードしない。見本を描画できなくても元の Markdown リンクは残す。
3. プレビューのある部品・チュートリアルだけを `tools/markdown/Documentation.UiExamples.props` に登録し、`docs/samples.md` からリンクする。Native、Browser、ドキュメントテストで同じ集合を使う。単独検証には `dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/components/button.md#save --verify` を使う。`--verify` がないと配信を起動する。
4. DocFX modern の検索欄とページ送り、`index.json` は維持し、検索 Worker だけを `Assets/search-worker.js` に差し替える。日本語名と API 名はタイトルから取り出す。別の呼び方は `aliases` に足す。DocFX 更新時は `init`、`+語 +語`、`index-ready`、`query-ready` の互換性をブラウザーで確認する。

### 部品見本と操作ガイド

- 部品のページでは、見出し → 説明の段落 → 実行例 → 検証の順で記述する。部品単体の見本は `## Playground` の下に一度だけ置く。同じ C# を部品のプロパティ編集と Runner の検証に使う。専用の `.story` がある部品では同じ初期状態を別の実行例にしない。比較する行は別見出しに置き、同じラベルのまま一つの条件だけ変える。状態を保存したり別の部品へ反映したりする例は UI ガイドに置く。
- `look-` で始まる描画例は白地。見本を `Align.Center()` で中央に置く。`look-style`、`look-color`、`look-size`、`look-icon`、`look-disabled`、`look-state`、`look-value` は中央の高さ 88px を表示する。背の高い例には固有の ID を使う。従来の暗い背景の例は全体を表示する。
- 既存の実行 ID を維持したまま操作例を移す場合は、部品 Markdown の末尾に `<!-- docs:guide-examples -->` と操作例を置き、ガイドの挿入位置に `<!-- docs:from-component button -->` のように部品ファイル名（拡張子なし）を指定する。どちらも空行で区切る。リンクと実行 ID は元の文書から解決される。掲載先は一箇所だけにし、部品からはガイドの `#example-…` へリンクする。新規の操作例はガイドに直接記述できる。
- 公開時は `--capture-previews` で実際の初期画面を取得する。画像未生成のローカルビルドでは「見本を表示」から起動できる。初期画面、最初のクリック、コード表示、停止、幅 320px と 1360px での収まりを確認する。

### 日本語ラベルの追加

`UiPreview.WithText` と `UiPreview.WithLabels` はカードごとに同梱フォントを登録し、UiSurface の後にエンジンを破棄する。
`Labels.otf` は [Noto Sans CJK JP Regular](https://github.com/notofonts/noto-cjk) の日本語フェイス（2.004、Adobe、[SIL OFL 1.1](../../samples/Lumyte.Documentation.Runner/Assets/ui-preview/OFL.txt)）のサブセット。改変版のファミリー名は Lumyte Labels。配布用フォントの name ID 13 にもライセンス全文を含める。
新しい文字を含む例を追加した場合に限り、FontTools 4.61.1 と Noto Sans CJK Regular の TTC を用意し、次を実行する。サイト生成やテストには Python も OS フォントも不要。

```sh
python3 tools/docs/preview-font.py /usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc
```

サブセットは ASCII と UI の `WithText`・`WithLabels` 実行コード・`UiPreview.CreateLabelFont` を呼ぶ宣言に含まれる文字を収録する。コードから読み取れない文字を動的に表示する場合は抽出条件も更新する。
