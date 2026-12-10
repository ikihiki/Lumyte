# .NETドキュメントサイト

サイト生成は`Lumyte.Documentation.Site`をdotnetで実行する。MarkdigでMarkdownを構文解析し、
RoslynでC#フェンスを色付けする。旧npm／markdown-it／highlight.jsの生成処理は使用しない。
Markdownの正本と実行例はdocs/features以下に維持する。

```sh
dotnet run --project tools/docs/Lumyte.Documentation.Site -c Release -- --publish-browser
```

必要な.NET SDK、Wasm workload、Slang、DXCは[開発環境](../../docs/development-environment.md)で準備する。
サイト生成だけならNode/npmは不要。Wasm SDK内部のツールはdotnet publishが管理する。
--publish-browserは既存の固定publish先を空にしてから生成し、古いhash付きruntimeファイルを混在させない。
出力はartifacts/documentation-siteで、生成物はコミットしない。
--commitの指定がなければgitのHEADを使い、CIでは対象SHAを明示する。

## 対話実行

`kind=drawing2d`の明示ブロックだけに実行ボタンを追加する。
ボタンを押すと、その例専用のiframeと.NET Wasm runtimeを起動する。
親ページの再起動は停止完了の応答を確認してからiframeを作り直す。
Browser hostはSource Generatorが生成したfactoryを直接呼び、反射で探索しない。

例の入力と状態はC#で処理し、Lumyte Renderer2D／WebGPUでsRGBターゲットへ描画する。
この最初のhostは、GPU完了後のreadback画素をCanvasのImageDataへコピーして提示する。
JavaScriptで図形・色・座標モデルを再実装する方式ではなく、WebGPUなしの代替描画も行わない。
readbackとコピーを毎フレーム行うため、低遅延・zero-copy・性能測定の実装ではない。

raw HTMLは実行せず、既知の専用コメントだけを埋め込みへ変換する。
リンクは公開対象ページへ向け、その他はコミット固定のGitHubへ向ける。
C#フェンスの本文はリンク変換の対象にせず、コード文字列を維持する。

## 検証

```sh
dotnet test tests/Tools/Lumyte.Documentation.Site.Tests -c Release
dotnet test tests/Tools/Lumyte.Documentation.Generators.Tests -c Release
dotnet test tests/Tools/Lumyte.Documentation.Tests -c Release
npm ci --ignore-scripts --prefix tools/docs/browser-tests
node tools/docs/deploy/validate.mjs artifacts/documentation-site
node tools/docs/browser-tests/verify.mjs artifacts/documentation-site
```

Nodeはここではブラウザー検証とCloudflare配信のために使い、サイトを生成しない。
Browser検証はChromeと既存のsoftware WebGPU設定を使い、CSPを有効にした状態で、
実画素・ポインター・クリック・キーボード・独立したリセット・停止・iframe再起動を確認する。
CHROMEでChrome実行ファイルを指定でき、証拠をartifacts/documentation-browser-testsへ保存する。

Cloudflareの設定と初回導入条件は[公開ガイド](../../docs/site/cloudflare-pages.md)を参照する。
公開検査はmainのコードを使うため、JS／Wasmに対応した検査・CSPを先にmainへ導入してから対話サイトを公開する。
