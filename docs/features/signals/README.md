# Signals

Signalsは、値が変わったときに、その値を使う計算や購読へ変更を伝える仕組みです。
Lumyte.Signalsは.NET 10の独立したライブラリです。UI、描画backend、DIコンテナ、手動pumpなしで使えます。

```text
Signal      元になる状態
  ↓ 読み取りを追跡
Computed    状態から導出する値
  ↓ 必要な外部反映
Effect      ログやhostへの通知
```

## はじめる

1. [最初のSignal](getting-started.md)：カウンターを操作し、値が変わることを確かめます。
2. [値と等価性](values.md)：同じ値の代入、comparer、読み取り専用の公開を学びます。
3. [派生値](computed.md)：必要になるまで計算しないComputedを観察します。
4. [Effectと購読](effects.md)：初回実行、変更通知、購読解除を確かめます。
5. [更新をまとめる](batching.md)：通常更新とBatchの通知回数を比べます。

サイトではC#の実行例を操作できます。**SignalsのプレビューにはWebGPUは不要です。**
実行するC#はMarkdownのコードブロックが正本で、同じfactoryをWasmとxUnitから呼びます。
プレビューのJavaScriptはボタンと値・ログの表示だけを担当し、Signalの計算を再実装しません。
GitHubでも通常のMarkdownとしてコードと期待結果を読めます。

## 何を選ぶか

- 元になる値を保持する → `Signal.Create`。
- 他の値から計算できる結果 → `Signal.Computed`。結果を別のSignalへ重複して保存しません。
- ログなど、値を返す計算ではない外部への反映 → `Signal.Effect`。
- 一連の変更をまとめて通知する → `Signal.Batch`。
- 読み取りだけを利用側へ公開する → `IReadSignal<T>`。

Effectの実行やComputedの計算は短い同期処理です。評価中の状態書き込みは拒否されます。
初回Effectは同期実行され、通常の変更通知は変更したcaller上で動きます。
UIスレッドへの自動配送があるわけではなく、配送境界はhostが明示します。

## 今回の範囲と続編

ここでは同期Signalの基本を扱います。動的な依存、`Peek`／`Untracked`、Scope、非同期処理、
配送先とエラー処理は続編で詳しく扱います。まだ存在しないAPIや他ライブラリの実行規則を前提にしません。
現行の[API概要](../../../src/Core/Lumyte.Signals/README.md)と
[設計判断](../../adr/signals/SIGNALS-0001-independent-signal-runtime.md)も参照できます。

## 実行例の検証

```sh
dotnet test tests/Tools/Lumyte.Documentation.Tests -c Release
```

Signals専用の例・WasmプロジェクトはDrawing2D・Slang・WebGPUに依存しません。
Documentationのテストは1プロジェクトに統合しているため、そのビルドでは2D用のSlangも必要です。
テスト本体はCPUで動作し、Signalシナリオだけを選ぶ場合は`--filter FullyQualifiedName~signals`を指定できます。

## 構成の参考

- [Preact Signals](https://preactjs.com/guide/v10/signals/)：状態モデルを作ってからUIへ接続する説明順。
- [Angular Signals](https://angular.dev/guide/signals)：遅延評価、動的な依存、追跡範囲の説明。
- [MobX](https://mobx.js.org/the-gist-of-mobx.html)：状態・更新・派生値・外部反映の役割分担。

説明の構成を参考にしています。各ライブラリのAPIや実行タイミングと互換という意味ではありません。
