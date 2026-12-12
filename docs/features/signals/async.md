# Signals：非同期処理と購読の寿命

購読はDisposeで終了します。非同期処理はSignal.FromAsyncで値・進行状態・再読み込みを追跡できます。

## 実行環境と操作

UIやCompositionを参照せず、Computed・Batch・Effect、async関数からの変換・再取得と購読解除後のモデル利用を確認します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/signals/async.md#async-lifetime
```

本文のC#コード自体を実行する例は、[Markdown版のSignals仕様サンプル](README.md)を参照してください。

## 実行コード

<!-- lumyte:example id=async-lifetime lane=integration -->
```csharp
using Lumyte.Signals;

var count = Signal.Create(0);
Computed<int> doubled = Signal.Computed(() => count.Value * 2);
var observed = new List<int>();
using (SignalEffect effect = Signal.Effect(() => observed.Add(doubled.Value)))
{
    Signal.Batch(() =>
    {
        count.Value = 1;
        count.Value = 2;
    });
}

count.Value = 3;
if (!observed.SequenceEqual([0, 4]) || doubled.Value != 6)
{
    throw new InvalidOperationException("Independent graph delivery or cleanup failed.");
}

var pending = new TaskCompletionSource<string>();
using AsyncSignal<string> asynchronous = Signal.FromAsync(async cancellationToken =>
{
    await Task.Yield();
    return await pending.Task.WaitAsync(cancellationToken);
});
Computed<bool> loading = Signal.Computed(() => asynchronous.Value.IsLoading);
if (!loading.Value)
{
    throw new InvalidOperationException("The asynchronous operation should start pending.");
}

pending.SetResult("ready");
AsyncSignalState<string> completed = await asynchronous.Completion;
if (!completed.HasValue || completed.Result != "ready" || loading.Value)
{
    throw new InvalidOperationException("Asynchronous conversion or computed delivery failed.");
}

AsyncSignalState<string> refreshed = await asynchronous.ReloadAsync();
if (refreshed.Result != "ready")
{
    throw new InvalidOperationException("Asynchronous reloading failed.");
}

Console.WriteLine("Signals smoke passed: async conversion, reload, independent graph, computed, batch, observer cleanup and shared values.");
```

コード内の期待結果が成立しなければ実行は失敗します。
