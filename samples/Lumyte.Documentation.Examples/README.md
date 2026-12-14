# Markdown由来の実行例

`docs/features/`の明示したMarkdownをAdditionalFilesとして読み、Source Generatorで実行例を生成する。
このassemblyはxUnitへ依存せず、テスト側から同じ実装を呼び出す。
このassemblyは矩形と円のfactoryと検証を扱う。
Signalsは[専用の例assembly](../Lumyte.Documentation.Signals.Examples/README.md)へ分離し、Drawing2DやSlangなしで利用できる。
Browser hostは別assemblyで、生成されたfactoryカタログを直接呼ぶ。

```sh
dotnet build samples/Lumyte.Documentation.Examples -c Release
dotnet test tests/Tools/Lumyte.Documentation.Tests -c Release
```

Drawing2Dの製品ビルドに必要なSlangとその依存は、[開発環境](../../docs/development-environment.md)で準備する。
