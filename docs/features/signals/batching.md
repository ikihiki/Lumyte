# 更新をまとめる

`Signal.Batch`は一連の同期更新のobserver通知をまとめます。
関連する複数の状態を変更するとき、中間状態の外部反映を避けたい場合に使います。

## 通常更新とBatchを比べる

どちらのボタンもleftとrightを1ずつ増やします。
「個別に更新」はEffectを2回、「Batchで更新」は最終状態について1回実行します。
初期状態を比較したい場合はカード上部の再起動で例を新規作成してください。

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

## 操作と期待結果

初回通知0の後、個別更新では1、2を観測します。
続くBatchでは中間値3を観測せず、最終値4だけを観測します。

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

## トランザクションではない

Batchは値の変更を巻き戻す仕組みではありません。途中で例外が起きても、完了した代入は残ります。
非同期処理をまたぐトランザクションでもなく、他スレッドからの更新全体を不可分にする保証でもありません。

また、通知をまとめることと、Batch内から読んだ値が更新されないことは別です。
更新順序と評価タイミングを利用者のモデルとして設計し、UIの再描画回数とEffect実行回数も同一視しないでください。

前：[Effectと購読](effects.md) ／ [Signalsの概要](README.md)
