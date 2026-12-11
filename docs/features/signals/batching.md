# 更新をまとめる

`Signal.Batch`で複数の更新をまとめると、Effectは最終状態を一度だけ受け取ります。
「個別に更新」と「Batchで更新」でログを比べてください。

<!-- lumyte:example id=coalesce kind=signals -->
```csharp
using Lumyte.Signals;
using Lumyte.Documentation.Examples;

var left = Signal.Create(0);
var right = Signal.Create(0);
var total = Signal.Computed(() => left.Value + right.Value);
var history = new List<string>();
var effect = Signal.Effect(() => history.Add($"total = {total.Value}"));
return new SignalExample(
    snapshot: () => new Dictionary<string, string>
    {
        ["left"] = left.Value.ToString(),
        ["right"] = right.Value.ToString(),
        ["total"] = total.Value.ToString(),
        ["Effect実行回数"] = history.Count.ToString(),
    },
    actions:
    [
        new("separate", "個別に更新", () => { left.Value++; right.Value++; }),
        new("batch", "Batchで更新", () => Signal.Batch(() => { left.Value++; right.Value++; })),
    ],
    log: () => history,
    dispose: effect.Dispose);
```

## トランザクションではない

Batchは通知をまとめるだけで、例外時に代入を巻き戻しません。非同期処理や他スレッドの更新を不可分にするものでもありません。

[Signalsの概要へ](README.md)

<!-- lumyte:verify -->
```csharp
example.Invoke("separate");
if (!example.Log.SequenceEqual(["total = 0", "total = 1", "total = 2"]))
{
    throw new InvalidOperationException("Separate assignments must publish their changes.");
}
example.Invoke("batch");
if (example.Values["total"] != "4" || !example.Log.SequenceEqual(["total = 0", "total = 1", "total = 2", "total = 4"]))
{
    throw new InvalidOperationException("Batch must publish only the final derived state.");
}
```
