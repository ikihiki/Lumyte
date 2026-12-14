# X/Yチャートのドキュメントサンプル

正本は[チャートの利用ガイド](../../docs/features/ui/charts/line-chart.md)です。
最初の折れ線、欠測と点順序、Wrapと共有Signalの3例を、同じMarkdownから生成します。
このコンソール入口は生成した検証シナリオを実行し、独自のサンプル実装は持ちません。

```sh
dotnet run --project samples/Lumyte.UI.Charts.Sample
```

サイトでは既存のDrawing2D Browserホストで3例を個別に起動できます。
コンソールの検証はCPU上の状態と描画記録を対象とし、GPU画素の検証ではありません。
ビルドには[開発環境](../../docs/development-environment.md)のSlangとDXCが必要です。
