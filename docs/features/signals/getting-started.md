# 最初のSignal

Signalは現在の値を持つオブジェクトです。`Signal.Create(0)`で作り、`Value`で読み書きします。
値が変わってもSignal自体の参照を置き換える必要はありません。

## カウンターを操作する

「+1」を押すと、C#で`count.Value`を更新します。表示されるcountは同じC#モデルから取得した値です。
`SignalExample`はドキュメントのhost接続用で、Signalそのものを使うために必須のAPIではありません。

<!-- lumyte:example id=counter kind=signals -->
```csharp
using Lumyte.Signals;
using Lumyte.Documentation.Examples;

var count = Signal.Create(0);
return new SignalExample(
    snapshot: () => new Dictionary<string, string>
    {
        ["count"] = count.Value.ToString(),
    },
    actions: [new("increment", "+1", () => count.Value++)]);
```

## 操作と期待結果

最初は0、1回押すと1、2回押すと2です。
別の実行例や再起動後のモデルとは状態を共有しません。

<!-- lumyte:verify -->
```csharp
if (example.Values["count"] != "0")
{
    throw new InvalidOperationException("Counter must start at zero.");
}
example.Invoke("increment");
example.Invoke("increment");
if (example.Values["count"] != "2")
{
    throw new InvalidOperationException("Each activation must increment the C# signal.");
}
```

## UIなしでも使える

通常のアプリケーションでは、`SignalExample`ではなく自分のモデルやサービスから`Value`を読み書きします。
Signalを作るだけでは表示やログは自動生成されません。自動的な派生計算にはComputed、外部反映にはEffectを使います。

次：[値と等価性](values.md) ／ [Signalsの概要](README.md)
