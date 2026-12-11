# 最初のSignal

`Signal.Create`で値を作り、`Value`で読み書きします。「+1」を押してみてください。

<!-- lumyte:example id=counter kind=signals -->
```csharp
using Lumyte.Signals;

var count = Signal.Create(0);
preview.Text("count", () => count.Value);
preview.Button("+1", () => count.Value++);
```

## 次のステップ

[値と等価性](values.md) → [派生値](computed.md) → [Effectと購読](effects.md) → [更新をまとめる](batching.md)

<!-- lumyte:verify -->
```csharp
if (count.Value != 0) throw new InvalidOperationException("Initial value must be zero.");
count.Value++;
count.Value++;
if (count.Value != 2) throw new InvalidOperationException("Each update must increment the signal.");
```
