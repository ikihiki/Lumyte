# 派生値を作る

他の状態から計算できる値は、`Signal.Computed`で表現します。
Computedは読み取り専用です。Effectで別のSignalへ結果を書き戻す必要はありません。

## 必要になるまで計算しない

「派生値を読む」を押すまで計算回数は0です。変更がなければ、繰り返し読んでもキャッシュを使います。
countを増やした後も、次に読むまでは再計算しません。
この例は表示用snapshotでComputedを読まず、読み取り操作そのものを観察できるようにしています。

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

## 操作と期待結果

初回読み取りで2を計算し、再読では計算回数を維持します。
元の値を変更した後、次の読み取りで4へ更新されます。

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

## 依存と注意点

計算回数カウンターは評価タイミングを見せるための計測です。
アプリの状態をComputed内から更新するためのものではありません。

計算中に実際に読んだSignalが依存になります。条件分岐で読まなくなったSignalは依存から外れます。
Computed同士を組み合わせることもできますが、循環する計算は拒否されます。

計算は純粋で短い同期処理にします。計算中のSignal書き込みは拒否されます。
非同期loaderをComputedへ渡すのではなく、別の`Signal.FromAsync`の仕組みを使います。

EffectがこのComputedを購読している場合、元の変更に伴う通知の処理でComputedが評価されることがあります。
このプレビューは**購読していない場合の遅延評価**を示すもので、すべての状況で明示的なボタン操作まで評価しないという意味ではありません。

前：[値と等価性](values.md) ／ 次：[Effectと購読](effects.md)
