# Lumyte.Documentation.Site

Markdownのリンクと実行例マーカーをMarkdigで変換し、DocFXで目次・検索・コード表示を含む静的サイトを生成する.NETツール。
[サイト構成と実行例の登録手順](../README.md)を参照してください。
不正なコミットSHA、リポジトリ外へのリンク、未publishのBrowser host、symlinkは拒否する。

```sh
dotnet run --project tools/docs/Lumyte.Documentation.Site -c Release -- --publish-browser
```

--rootはリポジトリroot、--commitは40桁のsource SHAを指定する。
--publish-browserは固定のartifacts/documentation-browserを空にしてdotnet publishし、古いhash付きruntime資源の混入を防ぐ。
事前にpublish済みのアプリを使う場合は代わりに--browser-rootを指定できる。wwwrootだけをサイトのinteractive以下へコピーする。
HTML内の任意コードを実行するテンプレートやMDXではない。
