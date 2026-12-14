# 実行可能MarkdownのSource Generator

`AdditionalFiles`のMarkdownから、`IIncrementalGenerator`でC#を生成する。
外部コマンド、ファイルへの生成物書き出し、コード実行は行わない。

- `LumyteDocumentationMode=Examples`: xUnit非依存の実行例クラスを生成する。
- `LumyteDocumentationMode=Tests`: 同じ文書とIDから、実行例クラスを呼ぶxUnit Factを生成する。
- このプロパティを`CompilerVisibleProperty`に登録する。
- 実行例とテストで同じMarkdownをAdditionalFilesに指定し、テストから実行例assemblyを参照する。
- 製品やxUnitの参照は通常のProjectReference／PackageReferenceで宣言する。

`lumyte:run`は現在の例へコードを追加し、`lumyte:example id=...`は独立例を開始する。
マーカーはトップレベルの専用HTMLコメントで、直後の非空csharpフェンスだけを実行対象にする。
通常のコードフェンスと、その内部にあるマーカーは実行しない。

ページ全体を一例にした場合はdefaultというIDになる。各例は別のクラス・メソッドとなり、ローカル状態を共有しない。
複数ブロックのスコープは同じ例の中だけで共有し、usingディレクティブはC#構文解析で取り出す。
`kind=drawing2d`の例はDrawingExample2Dを返すCreateを生成し、必須のlumyte:verifyブロックをRunAsyncへ分離する。
RunAsyncは新規Createの結果をexample変数へ入れ、検証終了後に破棄する。BrowserはCreateだけを呼ぶ。
全drawing例のdocumentパスとIDから、反射なしのDrawingExampleCatalogを生成する。
`kind=signals`は通常のローカル変数とpreview接続を記述する。戻り値は不要。
生成器がSignalPreviewCatalogと表示接続先の所有を担い、verifyは同じローカル変数のスコープで実行する。
それぞれのcatalogは対応するkindの例がある場合だけ出力し、別hostへの依存を持ち込まない。
この段階ではメソッド本体になるC#を対象とし、型宣言を含むプログラム全体や複数シナリオ分岐の文法は扱わない。

生成識別子はdocs以下の論理パスと例IDから決める。docs外のテストfixtureでは入力パス全体を使う。
診断LMDOC001は不正文書、LMDOC002は未指定／不正な生成モードをビルドエラーにする。
C#の診断は#lineで文書へ対応させる。追加したMarkdownが誤って無検証になるのを防ぐため、実行ブロックのないAdditionalFileもエラーとする。

## 検証

```sh
dotnet test tests/Tools/Lumyte.Documentation.Tests -c Release
```

統合テストはGeneratorDriverによる生成・診断の検証と、各文書から生成したFactの実行をまとめて行う。
生成された実行例はビルド中には実行されず、`dotnet test`で初めて動く。
