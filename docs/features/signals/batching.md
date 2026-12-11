# 更新をまとめる

`Signal.Batch`で複数の更新をまとめると、Effectは最終状態を一度だけ受け取ります。
「個別に更新」と「Batchで更新」でログを比べてください。

<!-- lumyte:example id=coalesce kind=signals -->
```csharp
using Lumyte.Signals;

var left = Signal.Create(0);
var right = Signal.Create(0);
var total = Signal.Computed(() => left.Value + right.Value);
var history = new List<string>();
var effect = Signal.Effect(() => history.Add($"total = {total.Value}"));
preview.Own(effect);
preview.Text("left", () => left.Value);
preview.Text("right", () => right.Value);
preview.Text("total", () => total.Value);
preview.Text("Effect実行回数", () => history.Count);
preview.Button("個別に更新", () => { left.Value++; right.Value++; });
preview.Button("Batchで更新", () => Signal.Batch(() => { left.Value++; right.Value++; }));
preview.Output(() => history);
```

## トランザクションではない

Batchは通知をまとめるだけで、例外時に代入を巻き戻しません。非同期処理や他スレッドの更新を不可分にするものでもありません。

[Signalsの概要へ](README.md)

<!-- lumyte:verify -->
```csharp
left.Value++;
right.Value++;
if (!history.SequenceEqual(["total = 0", "total = 1", "total = 2"]))
    throw new InvalidOperationException("Separate updates must notify individually.");
Signal.Batch(() => { left.Value++; right.Value++; });
if (total.Value != 4 || !history.SequenceEqual(["total = 0", "total = 1", "total = 2", "total = 4"]))
    throw new InvalidOperationException("Batch must notify only the final state.");
```
