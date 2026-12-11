# Effectと購読

Effectは、状態の変化をログなど外部へ反映するための同期observerです。
値を計算するだけならComputedを選びます。**Effect内から別のSignalへ書き戻す操作は拒否されます。**

## 初回実行と購読解除

Effectは作成時に同期実行され、初期値0がログへ入ります。
「+1」でログが増え、「購読を解除」の後はcountだけが変わり続けます。
このボタンはサンプルの学習用操作です。モデルやプレビューを停止するものではありません。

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

## 操作と期待結果

最初のログは`count = 0`です。更新後に1を記録し、解除後の2は記録しません。
Disposeは購読を解除するもので、共有するSignalの利用を失効させません。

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

## 寿命と実行場所

通常のアプリでは`using var effect = Signal.Effect(...)`などで所有者を明確にします。
この例ではfactoryから戻った後も購読が必要なため、hostが例を破棄するときにEffectをDisposeします。
複数の購読をまとめて所有する場合は`SignalScope`も使えます。

通常の通知は値を変更したcaller上で動きます。UIスレッドへの配送はhost側の責務です。
短い同期処理を前提とし、async voidによるEffectの継続や、awaitを越えた依存追跡を期待しないでください。

前：[派生値](computed.md) ／ 次：[更新をまとめる](batching.md)
