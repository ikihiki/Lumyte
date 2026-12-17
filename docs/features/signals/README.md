# Signals

Signalsは、値の変更を、その値を使う計算や購読へ伝える仕組みです。UIや描画backendなしでも使えます。

- [値を作る・更新する](#最初のsignal)
- [値と等価性](#値と等価性)
- [派生値を作る](#派生値を作る)
- [Effectと購読](#effectと購読)
- [更新をまとめる](#更新をまとめる)

各サンプルは独立して操作できます。WebGPUは不要です。

## 最初のSignal

`Signal.Create`で値を作り、`Value`で読み書きします。「+1」を押してみてください。

<!-- lumyte:example id=counter kind=signals -->
```csharp
using Lumyte.Signals;

var count = Signal.Create(0);
preview.Text("count", () => count.Value);
preview.Button("+1", () => count.Value++);
```

<!-- lumyte:verify -->
```csharp
if (count.Value != 0) throw new InvalidOperationException("Initial value must be zero.");
count.Value++;
count.Value++;
if (count.Value != 2) throw new InvalidOperationException("Each update must increment the signal.");
```

## 値と等価性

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

### 比較と読み取り

- 比較を変えるには、`Signal.Create("ready", StringComparer.OrdinalIgnoreCase)`のようにcomparerを渡します。
- オブジェクト内部の変更は自動追跡しません。値の差し替えと比較規則を設計してください。
- `IReadSignal<T>`で読み取りだけを公開できます。ただし、値のオブジェクトまで不変にはなりません。
- `Value`は依存を追跡します。追跡せずに読む場合は`Peek()`を使います。

<!-- lumyte:verify -->
```csharp
if (observations != 1) throw new InvalidOperationException("Effect must run initially.");
count.Value = count.Peek();
if (observations != 1) throw new InvalidOperationException("Equivalent assignment must not notify.");
count.Value++;
if (readOnly.Value != 1 || observations != 2) throw new InvalidOperationException("Changed value must notify once.");
```

## 派生値を作る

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

### 注意点

- 計算中に読んだSignalが依存になります。読まなくなったSignalは依存から外れます。
- 計算は短い同期処理にします。Signalへの書き込みや循環する計算は拒否されます。
- この例の計算回数は観察用です。Effectが購読している場合は、変更通知の処理中に再計算されることもあります。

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

## Effectと購読

`Signal.Effect`は、読んだSignalの変更をログなどへ反映します。作成時にも一度実行されます。
「購読を解除」の後は、countを増やしてもログは増えません。

<!-- lumyte:example id=observation kind=signals -->
```csharp
using Lumyte.Signals;

var count = Signal.Create(0);
var history = new List<string>();
var effect = Signal.Effect(() => history.Add($"count = {count.Value}"));
bool subscribed = true;
preview.Own(effect);
preview.Text("count", () => count.Value);
preview.Text("購読", () => subscribed ? "有効" : "解除済み");
preview.Text("Effect実行回数", () => history.Count);
preview.Button("+1", () => count.Value++);
preview.Button("購読を解除", () => { effect.Dispose(); subscribed = false; });
preview.Output(() => history);
```

### 購読の寿命

不要になったEffectは`Dispose()`で解除します。複数の購読をまとめて管理するには`SignalScope`を使います。
値を計算するだけなら、Effectではなく[Computed](#派生値を作る)を使ってください。

Effect内のSignal書き込みは拒否されます。通常の通知は値を変更したスレッドで動き、UIスレッドへの自動配送は行いません。
処理は同期的に書き、`await`を越える依存追跡は期待しないでください。

<!-- lumyte:verify -->
```csharp
if (!history.SequenceEqual(["count = 0"])) throw new InvalidOperationException("Initial observation must be synchronous.");
count.Value++;
effect.Dispose();
effect.Dispose();
count.Value++;
if (count.Value != 2 || !history.SequenceEqual(["count = 0", "count = 1"]))
    throw new InvalidOperationException("Disposal must stop observation, not the signal.");
```

## 更新をまとめる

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

### トランザクションではない

Batchは通知をまとめるだけで、例外時に代入を巻き戻しません。非同期処理や他スレッドの更新を不可分にするものでもありません。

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

## 次に試すこと

[購読だけを止める](async.md) ／ [コインを取ったときだけ加点する](../game/collection.md) ／ [別々の UI 部品で状態を共有する](../ui/concepts/sharing.md)

## 関連情報

[API概要](../../../src/Core/Lumyte.Signals/README.md) ／ [設計判断](../../adr/signals/SIGNALS-0001-independent-signal-runtime.md)
