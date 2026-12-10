# Lumyte.Documentation.Site

Markdigで正本のMarkdownを読み、静的HTML・CSS・実行ボタン・iframe起動scriptを生成する.NETツール。
C#の色付けにはRoslynのtokenを使い、元のコード文字列をエスケープして出力する。
不正なコミットSHA、リポジトリ外へのリンク、未publishのBrowser host、symlinkは拒否する。

```sh
dotnet run --project tools/docs/Lumyte.Documentation.Site -c Release -- --publish-browser
```

--rootはリポジトリroot、--commitは40桁のsource SHAを指定する。
--publish-browserは固定のartifacts/documentation-browserを空にしてdotnet publishし、古いhash付きruntime資源の混入を防ぐ。
事前にpublish済みのアプリを使う場合は代わりに--browser-rootを指定できる。wwwrootだけをサイトのinteractive以下へコピーする。
HTML内の任意コードを実行するテンプレートやMDXではない。
