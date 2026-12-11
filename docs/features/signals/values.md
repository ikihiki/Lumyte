# 値と等価性

同じ値を代入しても通知されません。既定の比較は`EqualityComparer<T>.Default`です。
「同じ値を代入」と「+1」でEffectの実行回数を比べてください。

<!-- lumyte:example id=equality kind=signals -->
```csharp
using Lumyte.Signals;

var count = Signal.Create(0);
IReadSignal<int> readOnly = count;
int observations = 0;
var effect = Signal.Effect(() => { _ = readOnly.Value; observations++; });
preview.Own(effect);
preview.Text("count", () => readOnly.Value);
preview.Text("Effect実行回数", () => observations);
preview.Button("同じ値を代入", () => count.Value = count.Peek());
preview.Button("+1", () => count.Value++);
```

## 比較と読み取り

- 比較を変えるには、`Signal.Create("ready", StringComparer.OrdinalIgnoreCase)`のようにcomparerを渡します。
- オブジェクト内部の変更は自動追跡しません。値の差し替えと比較規則を設計してください。
- `IReadSignal<T>`で読み取りだけを公開できます。ただし、値のオブジェクトまで不変にはなりません。
- `Value`は依存を追跡します。追跡せずに読む場合は`Peek()`を使います。

次：[派生値](computed.md)

<!-- lumyte:verify -->
```csharp
if (observations != 1) throw new InvalidOperationException("Effect must run initially.");
count.Value = count.Peek();
if (observations != 1) throw new InvalidOperationException("Equivalent assignment must not notify.");
count.Value++;
if (readOnly.Value != 1 || observations != 2) throw new InvalidOperationException("Changed value must notify once.");
```
