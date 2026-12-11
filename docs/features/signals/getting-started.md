# 最初のSignal

`Signal.Create`で値を作り、`Value`で読み書きします。「+1」を押してみてください。

<!-- lumyte:example id=counter kind=signals -->
```csharp
using Lumyte.Signals;
using Lumyte.Documentation.Examples;

var count = Signal.Create(0);
return new SignalExample(
    snapshot: () => new Dictionary<string, string>
    {
        ["count"] = count.Value.ToString(),
    },
    actions: [new("increment", "+1", () => count.Value++)]);
```

## 次のステップ

[値と等価性](values.md) → [派生値](computed.md) → [Effectと購読](effects.md) → [更新をまとめる](batching.md)

<!-- lumyte:verify -->
```csharp
if (example.Values["count"] != "0")
{
    throw new InvalidOperationException("Counter must start at zero.");
}
example.Invoke("increment");
example.Invoke("increment");
if (example.Values["count"] != "2")
{
    throw new InvalidOperationException("Each activation must increment the C# signal.");
}
```
