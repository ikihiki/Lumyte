# ドキュメントGeneratorの検証

GeneratorDriverを使い、実行例の独立性、xUnitラッパーの参照、期待結果の失敗伝播、
不正文書の診断位置、通常フェンスの除外、コンパイル診断のMarkdown行対応、AdditionalFileの更新を検証する。
製品の描画プロジェクトは参照しないため、SlangやGPUは不要。

```sh
dotnet test tests/Tools/Lumyte.Documentation.Generators.Tests -c Release
```
