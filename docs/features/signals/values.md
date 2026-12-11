# 値と等価性

同じ値を代入しても通知されません。既定の比較は`EqualityComparer<T>.Default`です。
「同じ値を代入」と「+1」でEffectの実行回数を比べてください。

<!-- lumyte:example id=equality kind=signals -->
```csharp
using Lumyte.Signals;
using Lumyte.Documentation.Examples;

var count = Signal.Create(0);
IReadSignal<int> readOnly = count;
int observations = 0;
var effect = Signal.Effect(() => { _ = readOnly.Value; observations++; });
return new SignalExample(
    snapshot: () => new Dictionary<string, string>
    {
        ["count"] = readOnly.Value.ToString(),
        ["Effect実行回数"] = observations.ToString(),
    },
    actions:
    [
        new("same", "同じ値を代入", () => count.Value = count.Peek()),
        new("increment", "+1", () => count.Value++),
    ],
    dispose: effect.Dispose);
```

## 比較と読み取り

- 比較を変えるには、`Signal.Create("ready", StringComparer.OrdinalIgnoreCase)`のようにcomparerを渡します。
- オブジェクト内部の変更は自動追跡しません。値の差し替えと比較規則を設計してください。
- `IReadSignal<T>`で読み取りだけを公開できます。ただし、値のオブジェクトまで不変にはなりません。
- `Value`は依存を追跡します。追跡せずに読む場合は`Peek()`を使います。

次：[派生値](computed.md)

<!-- lumyte:verify -->
```csharp
if (example.Values["Effect実行回数"] != "1")
{
    throw new InvalidOperationException("Effect must run initially.");
}
example.Invoke("same");
if (example.Values["Effect実行回数"] != "1")
{
    throw new InvalidOperationException("Equivalent assignment must not notify.");
}
example.Invoke("increment");
if (example.Values["count"] != "1" || example.Values["Effect実行回数"] != "2")
{
    throw new InvalidOperationException("A changed value must notify once.");
}
```
