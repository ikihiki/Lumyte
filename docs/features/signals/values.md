# 値と等価性

`Signal<T>.Value`への代入は、現在値と等価かどうかを比較します。
等価なら変更通知を発生させません。既定の比較は`EqualityComparer<T>.Default`です。

## 同じ値を代入する

「同じ値を代入」ではEffect実行回数が増えず、「+1」では1回増えます。
`IReadSignal<int>`からは値を読めますが、`Value`へ代入するAPIは公開されません。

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

## 操作と期待結果

初回Effectが1回実行されています。同じ値の代入では1回のまま、実際に変更すると2回になります。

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

## カスタム比較とオブジェクト

`Signal.Create("ready", StringComparer.OrdinalIgnoreCase)`のようにcomparerを指定できます。
comparerは純粋な比較処理にし、評価中に別の状態を書き換えないでください。

オブジェクトの内部やListの要素まで自動で監視する仕組みではありません。
コレクションを内部で変更するだけで通知されると考えず、値の差し替えと比較規則を設計します。
`IReadSignal<T>`もオブジェクトのdeep freezeを行うものではありません。

`Value`は追跡される読み取り、`Peek()`は周囲の評価へ依存を追加しない読み取りです。
通常はValueを使い、追跡を外す必要がある場合だけPeekを選びます。

前：[最初のSignal](getting-started.md) ／ 次：[派生値](computed.md)
