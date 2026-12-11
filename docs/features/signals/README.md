# Signals

Signalsは、値の変更を、その値を使う計算や購読へ伝える仕組みです。
UIや描画backendなしでも使えます。

- **状態**：`Signal.Create`で値を保持します。
- **派生値**：`Signal.Computed`で他の状態から計算します。
- **外部への反映**：`Signal.Effect`でログや通知を更新します。

## 学ぶ

1. [最初のSignal](getting-started.md) — 値を作って更新する。
2. [値と等価性](values.md) — 同じ値を代入したときの動作。
3. [派生値](computed.md) — 計算結果とキャッシュ。
4. [Effectと購読](effects.md) — 変更の監視と購読解除。
5. [更新をまとめる](batching.md) — Batchで通知をまとめる。

各ページでC#のサンプルを操作できます。WebGPUは不要です。

詳細：[API概要](../../../src/Core/Lumyte.Signals/README.md) ／ [設計判断](../../adr/signals/SIGNALS-0001-independent-signal-runtime.md)
