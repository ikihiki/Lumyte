# Signalsの実行例

入門5ページのC#をAdditionalFilesから生成する、xUnit非依存のassembly。
本文ではローカル変数のSignalを直接使い、preview.Text／Buttonで表示・操作へ接続する。
SignalPreviewは生成コードが所有する表示接続先であり、サンプルの戻り値やモデルではない。
購読はpreview.Ownで寿命を登録し、終了・起動失敗時に解除する。
モデルの計算はLumyte.Signalsで行い、BrowserでもxUnitでも同じfactoryと操作を使う。
Drawing2D・GPU・Slangへの参照は持たない。

```sh
dotnet build samples/Lumyte.Documentation.Signals.Examples -c Release
dotnet test tests/Tools/Lumyte.Documentation.Tests -c Release
```

例assembly単体のビルドにSlangは不要。Documentationの統合テストは2Dも含むため、ビルドにはSlangが必要です。
