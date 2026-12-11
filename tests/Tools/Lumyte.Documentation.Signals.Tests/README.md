# Signalsドキュメントのシナリオ

Markdownのkind=signals／lumyte:verifyから5つのFactを生成する。
同じSignalExampleのfactory・操作をBrowser hostでも使う。
追加テストで独立した状態、Dispose、xUnit／Graphics非依存の境界を検証する。
CPUレーンで実行し、GPU・Slang・Wasm workloadを要求しない。

```sh
dotnet test tests/Tools/Lumyte.Documentation.Signals.Tests -c Release
```
