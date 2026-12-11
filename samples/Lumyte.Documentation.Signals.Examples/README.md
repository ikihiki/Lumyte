# Signalsの実行例

入門5ページのC#をAdditionalFilesから生成する、xUnit非依存のassembly。
SignalExampleは値のsnapshot・名前付き操作・観測ログ・所有する購読のDisposeだけをhostへ公開する。
モデルの計算はLumyte.Signalsで行い、BrowserでもxUnitでも同じfactoryと操作を使う。
Drawing2D・GPU・Slangへの参照は持たない。

```sh
dotnet build samples/Lumyte.Documentation.Signals.Examples -c Release
dotnet test tests/Tools/Lumyte.Documentation.Tests -c Release
```

例assembly単体のビルドにSlangは不要。Documentationの統合テストは2Dも含むため、ビルドにはSlangが必要です。
