# 派生値を作る

`Signal.Computed`は、他のSignalから値を計算します。結果はキャッシュされ、必要になるまで計算しません。
「派生値を読む」を押し、countを変更してからもう一度読んでみてください。

<!-- lumyte:example id=lazy kind=signals -->
```csharp
using Lumyte.Signals;
using Lumyte.Documentation.Examples;

var count = Signal.Create(1);
int computations = 0;
var doubled = Signal.Computed(() => { computations++; return count.Value * 2; });
string lastRead = "未読";
return new SignalExample(
    snapshot: () => new Dictionary<string, string>
    {
        ["count"] = count.Value.ToString(),
        ["最後に読んだ派生値"] = lastRead,
        ["計算回数"] = computations.ToString(),
    },
    actions:
    [
        new("read", "派生値を読む", () => lastRead = doubled.Value.ToString()),
        new("increment", "count +1", () => count.Value++),
    ]);
```

## 注意点

- 計算中に読んだSignalが依存になります。読まなくなったSignalは依存から外れます。
- 計算は短い同期処理にします。Signalへの書き込みや循環する計算は拒否されます。
- この例の計算回数は観察用です。Effectが購読している場合は、変更通知の処理中に再計算されることもあります。

次：[Effectと購読](effects.md)

<!-- lumyte:verify -->
```csharp
if (example.Values["計算回数"] != "0")
{
    throw new InvalidOperationException("Computed must be lazy.");
}
example.Invoke("read");
example.Invoke("read");
if (example.Values["最後に読んだ派生値"] != "2" || example.Values["計算回数"] != "1")
{
    throw new InvalidOperationException("Unchanged reads must reuse the cached value.");
}
example.Invoke("increment");
if (example.Values["計算回数"] != "1")
{
    throw new InvalidOperationException("An unobserved computed must not evaluate on assignment.");
}
example.Invoke("read");
if (example.Values["最後に読んだ派生値"] != "4" || example.Values["計算回数"] != "2")
{
    throw new InvalidOperationException("The next read must use the latest source value.");
}
```
