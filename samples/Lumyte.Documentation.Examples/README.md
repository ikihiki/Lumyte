# Markdown由来の実行例

`docs/features/`の明示したMarkdownをAdditionalFilesとして読み、Source Generatorで実行例を生成する。
このassemblyはxUnitへ依存せず、テスト側から同じ実装を呼び出す。
現時点ではSignals・矩形・円の3例を扱い、サイトやNative／Browser起動hostはまだ含まない。

```sh
dotnet build samples/Lumyte.Documentation.Examples -c Release
dotnet test tests/Tools/Lumyte.Documentation.Tests -c Release
```

Drawing2Dの製品ビルドに必要なSlangとその依存は、[開発環境](../../docs/development-environment.md)で準備する。
