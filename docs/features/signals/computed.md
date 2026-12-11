# 派生値を作る

`Signal.Computed`は、他のSignalから値を計算します。結果はキャッシュされ、必要になるまで計算しません。
「派生値を読む」を押し、countを変更してからもう一度読んでみてください。

<!-- lumyte:example id=lazy kind=signals -->
```csharp
using Lumyte.Signals;

var count = Signal.Create(1);
int computations = 0;
var doubled = Signal.Computed(() => { computations++; return count.Value * 2; });
string lastRead = "未読";
preview.Text("count", () => count.Value);
preview.Text("最後に読んだ派生値", () => lastRead);
preview.Text("計算回数", () => computations);
preview.Button("派生値を読む", () => lastRead = doubled.Value.ToString());
preview.Button("count +1", () => count.Value++);
```

## 注意点

- 計算中に読んだSignalが依存になります。読まなくなったSignalは依存から外れます。
- 計算は短い同期処理にします。Signalへの書き込みや循環する計算は拒否されます。
- この例の計算回数は観察用です。Effectが購読している場合は、変更通知の処理中に再計算されることもあります。

次：[Effectと購読](effects.md)

<!-- lumyte:verify -->
```csharp
if (computations != 0) throw new InvalidOperationException("Computed must be lazy.");
if (doubled.Value != 2 || doubled.Value != 2 || computations != 1)
    throw new InvalidOperationException("Unchanged reads must reuse the cache.");
count.Value++;
if (computations != 1) throw new InvalidOperationException("Assignment must not evaluate an unobserved computed.");
if (doubled.Value != 4 || computations != 2)
    throw new InvalidOperationException("Next read must use the latest value.");
```
