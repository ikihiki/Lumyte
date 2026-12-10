# ドキュメントのxUnit実行

Signalsのdefault、2Dのrectangle、circleを、それぞれ一つのFactとしてビルド時に生成する。
本文の初期化・操作・期待結果はxUnit非依存の実行例assemblyに一度だけ生成し、Factから呼ぶ。
期待結果の例外はxUnitの失敗となる。現在は一例が一シナリオで、検証専用ブロックの分離はまだ扱わない。

```sh
dotnet test tests/Tools/Lumyte.Documentation.Tests -c Release
dotnet test tests/Tools/Lumyte.Documentation.Tests -c Release --filter FullyQualifiedName~rectangle
```

ビルドには.NET SDK、Slangとその依存が必要。テスト本体はGPU・native library・外部プロセスを使わないCPU検証である。
CPU記録の成功は画面表示やGPU画素の正しさを保証しない。
