# ドキュメントのxUnit実行

2Dのrectangleとcircleを、それぞれ一つのFactとしてビルド時に生成する。
本文の初期化・操作・期待結果はxUnit非依存の実行例assemblyに一度だけ生成し、Factから呼ぶ。
期待結果の例外はxUnitの失敗となる。Signalsのシナリオは独立したLumyte.Documentation.Signals.Testsプロジェクトへ移した。対話2D例ではfactoryとlumyte:verifyを分離し、Browserには検証を混ぜない。
追加の手書きテストでfactoryの独立性・再生成・解放と、xUnit非依存境界も検証する。

```sh
dotnet test tests/Tools/Lumyte.Documentation.Tests -c Release
dotnet test tests/Tools/Lumyte.Documentation.Tests -c Release --filter FullyQualifiedName~rectangle
```

ビルドには.NET SDK、Slangとその依存が必要。テスト本体はGPU・native library・外部プロセスを使わないCPU検証である。
CPU記録の成功は画面表示やGPU画素の正しさを保証しない。
