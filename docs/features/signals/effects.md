# Effectと購読

`Signal.Effect`は、読んだSignalの変更をログなどへ反映します。作成時にも一度実行されます。
「購読を解除」の後は、countを増やしてもログは増えません。

<!-- lumyte:example id=observation kind=signals -->
```csharp
using Lumyte.Signals;
using Lumyte.Documentation.Examples;

var count = Signal.Create(0);
var history = new List<string>();
var effect = Signal.Effect(() => history.Add($"count = {count.Value}"));
bool subscribed = true;
return new SignalExample(
    snapshot: () => new Dictionary<string, string>
    {
        ["count"] = count.Value.ToString(),
        ["購読"] = subscribed ? "有効" : "解除済み",
        ["Effect実行回数"] = history.Count.ToString(),
    },
    actions:
    [
        new("increment", "+1", () => count.Value++),
        new("unsubscribe", "購読を解除", () => { effect.Dispose(); subscribed = false; }),
    ],
    log: () => history,
    dispose: effect.Dispose);
```

## 購読の寿命

不要になったEffectは`Dispose()`で解除します。複数の購読をまとめて管理するには`SignalScope`を使います。
値を計算するだけなら、Effectではなく[Computed](computed.md)を使ってください。

Effect内のSignal書き込みは拒否されます。通常の通知は値を変更したスレッドで動き、UIスレッドへの自動配送は行いません。
処理は同期的に書き、`await`を越える依存追跡は期待しないでください。

次：[更新をまとめる](batching.md)

<!-- lumyte:verify -->
```csharp
if (!example.Log.SequenceEqual(["count = 0"]))
{
    throw new InvalidOperationException("Initial observation must be synchronous.");
}
example.Invoke("increment");
example.Invoke("unsubscribe");
example.Invoke("unsubscribe");
example.Invoke("increment");
if (example.Values["count"] != "2" || !example.Log.SequenceEqual(["count = 0", "count = 1"]))
{
    throw new InvalidOperationException("Unsubscription must preserve the model and stop notifications.");
}
```
