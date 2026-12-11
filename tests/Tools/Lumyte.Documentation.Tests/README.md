# Documentationの統合テスト

Documentation関連の.NETテストは、この一つのプロジェクトで実行する。

- `Generators/`：実際のコード生成・コンパイル・診断・Markdown更新。
- `Site/`：DocFX生成・リンク変換・安全化・コードフェンス。
- `Signals/`：独立したモデル、購読の解放、Graphics／xUnit非依存境界。
- `Drawing2D/`：独立した描画例、入力、再生成、解放。
- Source Generator：SignalsとDrawing2DのMarkdownから、同じfactoryを検証するFactを生成。

```sh
dotnet test tests/Tools/Lumyte.Documentation.Tests -c Release
```

必要な場合は名前で絞り込める。

```sh
dotnet test tests/Tools/Lumyte.Documentation.Tests -c Release --filter FullyQualifiedName~signals
dotnet test tests/Tools/Lumyte.Documentation.Tests -c Release --filter FullyQualifiedName~Generators
```

フィルターは実行対象を選ぶもので、参照プロジェクトのビルドを省くものではない。
統合テストのビルドにはDrawing2D用のSlangが必要。実行はCPUレーンで、GPUやWasm workloadは不要。
Signals.Examples／Signals.Browserの単体ビルドは引き続きDrawing2DやSlangへ依存しない。
Browserの実画面・入力・WebGPU提示は、公開前のBrowser検証で別途確認する。
