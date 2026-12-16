# 実行可能MarkdownのSource Generator

`AdditionalFiles`のMarkdownから、`IIncrementalGenerator`でC#を生成する。
外部コマンド、ファイルへの生成物書き出し、コード実行は行わない。

- `LumyteDocumentationMode=Examples`: xUnit非依存の実行例クラスを生成する。
- `LumyteDocumentationMode=Programs`: 通常の実行例に加え、documentパス＋例IDを指定する反射不要の`SampleProgramCatalog`を生成する。
- `LumyteDocumentationMode=Tests`: 同じ文書とIDから、実行例クラスを呼ぶxUnit Factを生成する。
- `LumyteDocumentationMode=ProgramTests`: ID指定のプログラムを呼ぶFactを生成し、終了コード0を検証する。
- `LumyteDocumentationMode=Declarations`: 補助型だけを生成する。通常の利用例と、host／CI用の補助型で同じ正本を使う。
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
`lumyte:declarations`はページ内の補助型をコンパイル単位として生成する。呼び出し側の実行ブロックと、型の定義を同じページで読める。
`lumyte:arguments`は自動検証時の引数配列を指定する。通常実行ではCLIの引数をそのまま使用する。
`lane=cpu|integration|gpu`は生成FactのExecution traitを指定する。
`LumyteDocumentationCatalogOnly`はBrowser専用例をNativeで発見するためのIDだけを登録し、実行成功を偽装しない。
`LumyteDocumentationDeclarationsOnly`は共有型だけを取り込む。

Browser Runnerでは、`ControlsGenerator`がUI部品の`## Playground`付きページからもコードを生成する。
既存の見本と`[ComposeParameter]`の型情報を組み合わせ、実行時のリフレクションなしで見本を編集する。
対象のファクトリーや引数を解決できない場合は`LMDOC003`を確認する。
追加手順は[部品のPlayground](../../docs/README.md#部品の-playground)を参照する。

別のSource Generatorが処理する属性付き型には、[宣言の前処理](../Documentation.Declarations.targets)を使う。
通常ビルド内で同じSource GeneratorをDeclarationsモードで実行し、補助型だけをobjへ出力する。
その後、通常のコンパイラーでComposition／Execution／Diagnosticsなどの生成器を実行し、Programsモードで本文とIDカタログを生成する。
既存生成器への文書固有処理の追加や、Python・手動の事前生成は不要。型の二重生成を防ぐため、前処理済みプロパティをコンパイラーへ渡す。

生成識別子はdocs以下の論理パスと例IDから決める。docs外のテストfixtureでは入力パス全体を使う。
診断LMDOC001は不正文書、LMDOC002は未指定／不正な生成モードをビルドエラーにする。
C#の診断は#lineで文書へ対応させる。追加したMarkdownが誤って無検証になるのを防ぐため、実行ブロックのないAdditionalFileもエラーとする。

## 検証

```sh
dotnet test tests/Tools/Lumyte.Documentation.Tests -c Release
```

統合テストはGeneratorDriverによる生成・診断の検証と、各文書から生成したFactの実行をまとめて行う。
生成された実行例はビルド中には実行されず、`dotnet test`で初めて動く。
