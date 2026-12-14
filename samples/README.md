# ドキュメントのサンプルを実行する

サンプル本体は [機能ドキュメント](../docs/README.md) のC#コードブロックです。
`Lumyte.Documentation.Runner` だけを使い、文書のIDで実行します。別のサンプル用C#やプロジェクトは追加しません。

[開発環境](../docs/development-environment.md)を有効化してください。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --list
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/ui/layout.md#workflow
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/execution/README.md#workflow --host --di
```

IDに続く引数はそのまま文書の `args` に渡します。終了コードも文書の実行結果を返します。
IDの省略や未登録IDは終了コード1です。[サンプル一覧](../docs/samples.md)から選べます。
必要なOS・GPU・native library・フォント・サーバーは各文書で確認してください。
別backendへの暗黙の切替や、不足環境を成功扱いする処理はありません。

## Browser

同じプロジェクトのBrowser構成をpublishし、選択したページを配信します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/audio/browser.md#workflow --port 8000
```

表示されたURLを開いてください。WebAudioはページ上の開始ボタンから動かします。
SignalsはWebGPU不要、2D／Graphicsの例はWebGPU対応ブラウザーが必要です。
Ctrl+Cで配信を停止します。

CIや静的配信向けに、Wasmを一度だけ生成することもできます。

```sh
dotnet publish samples/Lumyte.Documentation.Runner -c Release -m:1 -p:LumyteSamplePlatform=Browser -o artifacts/browser/documentation
```

`wwwroot` 全体を配信します。各機能ページは一つの `_framework` を共有します。
prebuilt consumerでは `LUMYTE_DOCUMENTATION_BROWSER_ROOT` に公開済みの `wwwroot` を指定します。consumerからの再ビルドは禁止です。

## テストとAOT

```sh
dotnet test tests/Tools/Lumyte.Documentation.Tests -c Release
dotnet publish samples/Lumyte.Documentation.Runner -c Release -p:LumyteSamplePlatform=Aot -p:PublishAot=true -o artifacts/documentation-aot
artifacts/documentation-aot/Lumyte.Documentation.Runner --id features/ui/layout.md#workflow
```

`Aot` はAOT対応の利用例を収録し、Nativeと同じ文書・IDを使用します。
CEFのengine-free IPC fixtureとnative probeは、同じcsprojの `Helper`／`Probe` 構成を使います。一般のサンプルの選択には使いません。
