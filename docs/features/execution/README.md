# Execution

「音声を作ったスレッドで再生したい」なら、**どこで動かすか**を Execution に登録します。「二つの処理が終わったら次に進みたい」なら、**何を待つか**を[パイプライン](../pipelines/README.md)で表します。両方を組み合わせることもできます。

## 実行の準備を確認する

「準備する」を押すと、状態が `Unprepared` から `Created` に変わります。

<!-- lumyte:example id=prepare kind=signals -->
```csharp
using Lumyte.Execution;

var runtime = new ExecutionRuntime([]);
preview.Text("状態", () => runtime.Status);
preview.Button("準備する", () =>
{
    if (runtime.Status == ExecutionStatus.Unprepared)
        runtime.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.Cooperative,
            1, new ExecutionOptions());
});
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("準備する");
if (runtime.Status != ExecutionStatus.Created)
{
    throw new InvalidOperationException("Unexpected preview state.");
}
```

この例ではモジュールを登録せず、準備だけを行います。`Created` はまだ実行開始前です。実際の音声の開始・停止は[ブラウザーの音声処理](../audio/execution-browser.md)で試せます。

## ホストで何を進めるか

ホストは `PrepareOnCurrentHost` を呼んだスレッドです。準備は一度だけ行います。次の二つは別の設定です。

- **所有スレッドの配置**（`OwnerPlacement`）：例えば音声デバイスを初期化したスレッドで操作するために、ホスト（`Host`）か専用スレッド（`Dedicated`）に仕事を割り当てます。
- **CPU ジョブの実行方法**（`CpuExecutionMode`）：ホストが少しずつ進める `Cooperative` か、同時実行数を指定する `ThreadPool` を選びます。ブラウザーでは `Host` と `Cooperative`、同時実行数 1 を使います。

手元の例の `Pump()` はホストのループを 1 回分進めます。通常の起動から停止までは次の流れです。

```text
PrepareOnCurrentHost → Created
StartAsync           → Starting  → Running
StopAsync            → Quiescing → Stopping → Stopped
```

1. `PumpHostLifecycle` でホスト上の初期化や終了処理を進めます。
2. `PumpJobs` で協調実行の CPU ジョブを進めます。非同期処理が待ちから戻った後の続きも対象です。
3. ホストに配置した例では `Running`・`Quiescing` 中に `RunHostPhase` も呼びます。通常のコマンドと、ホストに割り当てた更新を進めるためです。

**起動や停止が終わらないとき**は、ホスト自身が未完了の処理を `.Wait()` や `.Result` で待っていないか確認します。例の `Wait` はホストで `Pump()` を繰り返し、完了してから結果を取り出します。ブラウザーではイベントループに制御を返します。

## 受け付けた時点と終わった時点を分ける

手元の例では `DemoVoice` が実体への参照を持ち、`PlayAsync()` を呼ぶと所有スレッドに仕事を送ります。同じスレッドから送ってもキューを経由します。

```text
PlayAsync() → キューに入る → 所有側で PlayCore() が戻る → await が完了
```

- `CommandPort.Enqueue` の `Accepted` は受付成功です。生成された送信メソッドなら、操作の成功を `await voice.PlayAsync()` で確認します。例では `Playing` が真になったという意味で、最後まで再生したという意味ではありません。
- 送信が返す `ValueTask` は一度だけ待ちます。`AsTask()` に変換した場合は、その `Task` を待ちます。完了済みでも結果を取り出すまでは受付枠を使うので、`QueueFull` が続くときは結果の取り忘れを調べます。
- 短い同期処理にはコマンドを使います。I/O や別のコマンドを待つなら CPU のワークフローで `await` します。通常の同期ハンドラーから別の仕事は投入できません。

## 二つのバッファを一つずつ返す

`ExecutionOptions.MaxPayloadBytes` はコマンドが参照する配列の中身まで数えません。ここでは別に `Lumyte.Memory` を使い、16 バイトずつ借りた CPU バッファを一つずつ返します。実機の GPU や音声デバイスは使いません。

「次の記録」で、開始時に記録した三つの時点を比べます。最初の返却で計上額がいくら減るか、予想してみてください。

<!-- lumyte:example id=buffer-return kind=signals -->
```csharp
using Lumyte.Memory;

static async Task<ulong[]> MeasureAsync()
{
    var pool = new MemoryPoolId("cpu");
    await using var manager = new MemoryManager();
    await using var scope = manager.CreateScope("preview");
    ulong Used() => manager.GetSnapshot(pool).CommittedBytes;

    var first = await scope.RentAsync<byte>(pool, 16, MemoryPurpose.Build);
    var second = await scope.RentAsync<byte>(pool, 16, MemoryPurpose.Build);
    ulong both = Used();
    first.Dispose();
    ulong one = Used();
    second.Dispose();
    return [both, one, Used()];
}

var records = MeasureAsync();
int step = 0;
preview.Text("返却済み", () => $"{step} / 2");
preview.Text("計上額（バイト）", () =>
    records.IsCompleted ? records.GetAwaiter().GetResult()[step].ToString() : "記録中");
preview.Button("次の記録", () => step = Math.Min(step + 1, 2));
```

<!-- lumyte:verify -->
```csharp
ulong[] bytes = await records;
if (step != 0 || bytes[step] != 65536)
    throw new InvalidOperationException("Both buffers should share one default CPU chunk.");
preview.Invoke("次の記録");
if (step != 1 || bytes[step] != 65536)
    throw new InvalidOperationException("The second buffer still holds the chunk.");
preview.Invoke("次の記録");
if (step != 2 || bytes[step] != 0)
    throw new InvalidOperationException("The last return should release the chunk.");
```

この例では二つが同じ 64 KiB の領域（チャンク）を共有します。一つ目を返しても 65,536 バイトのまま、最後に返すと 0 です。計上額が変わらなくても、返した方の領域は使えません。

次へ：[バッファの所有と返却](ownership.md) ／ [依存関係と完了通知](../pipelines/README.md) ／ [診断](../diagnostics/README.md)

## 手元での実行と検証

`DemoModule` を登録し、音声を模したオブジェクトを生成して、再生・停止・破棄の順に操作します。実際の音声デバイスは不要です。

## 実行環境と操作

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/execution/README.md#workflow
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/execution/README.md#workflow --di
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/execution/README.md#workflow --host
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/execution/README.md#workflow --host --di
```

**チャレンジ：** 既定の実行と `--host` の出力で `Host` と `Owner` を比べます。既定では専用スレッドなので異なる番号、`--host` では同じ番号になります。`--di` を付けてもこの関係は変わりません。どの構成でも `DestroyAsync` の完了後に実体の `Destroyed` を確認します。

`DemoModule.Declare` は同じ所有者の操作を同じグループに登録し、受付順に処理します。`Configure` は専用スレッドでは 10 ms 周期、ホストではフェーズに合わせて更新するように設定します。`Updates` は実行中の更新回数で、固定値ではありません。

DI を使う場合の登録は次の 2 行です。終了時は `StopAsync` が成功してからプロバイダーを破棄します。

```csharp
services.AddSingleton<IExecutionModule, DemoModule>();
services.AddSingleton<ExecutionRuntime>();
```

詳しくは[実行基盤の API](../../../src/Core/Lumyte.Execution/README.md)と[コマンドの生成](../../../src/Core/Lumyte.Execution.Generators/README.md)を参照してください。

### ベンチマーク

```sh
dotnet run --project build -c Release -- --target Benchmark --benchmark-area core --benchmark-project Lumyte.Execution --benchmark-mode screen
```

Linux x64 の Native AOT で試す場合も、公開したランチャーに同じ ID とオプションを渡します。

```sh
dotnet publish samples/Lumyte.Documentation.Runner -c Release -r linux-x64 -p:LumyteSamplePlatform=Aot -p:PublishAot=true -o artifacts/documentation-aot
artifacts/documentation-aot/Lumyte.Documentation.Runner --id features/execution/README.md#workflow --host
```

専用スレッドの起床遅延・p99、実際の音声デバイスの性能、全スレッドの割り当て、Native AOT／Wasm の性能はこのベンチマークの対象外です。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
global::Lumyte.Execution.Sample.Program.Run(args);
```

## 所有スレッドと実行

<!-- lumyte:declarations -->
```csharp
using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Lumyte.Execution.Sample;

internal static class Program
{
    internal static void Run(string[] args)
    {
        bool host = args.Contains("--host", StringComparer.Ordinal);
        bool useDi = args.Contains("--di", StringComparer.Ordinal);
        ServiceProvider? provider = null;
        DemoModule audio;
        ExecutionRuntime runtime;
        if (useDi)
        {
            var services = new ServiceCollection();
            services.AddSingleton<IExecutionModule, DemoModule>();
            services.AddSingleton<ExecutionRuntime>();
            provider = services.BuildServiceProvider();
            runtime = provider.GetRequiredService<ExecutionRuntime>();
            audio = provider.GetServices<IExecutionModule>().OfType<DemoModule>().Single();
        }
        else
        {
            audio = new DemoModule();
            runtime = new ExecutionRuntime([audio]);
        }

        runtime.PrepareOnCurrentHost(host ? OwnerPlacement.Host : OwnerPlacement.Dedicated, host ? CpuExecutionMode.Cooperative : CpuExecutionMode.ThreadPool, host ? 1 : 4, new ExecutionOptions());
        void Pump()
        {
            runtime.PumpHostLifecycle(64, TimeSpan.FromMilliseconds(2));
            runtime.PumpJobs(64, TimeSpan.FromMilliseconds(2));
            if (host && runtime.Status is ExecutionStatus.Running or ExecutionStatus.Quiescing)
            {
                runtime.RunHostPhase(audio.HostPhase, 64, TimeSpan.FromMilliseconds(2));
            }
        }

        void Wait(Task task)
        {
            long start = Stopwatch.GetTimestamp();
            while (!task.IsCompleted)
            {
                Pump();
                if (Stopwatch.GetElapsedTime(start) > TimeSpan.FromSeconds(10))
                {
                    throw new TimeoutException("The host did not finish the operation.");
                }

                Thread.Sleep(1);
            }

            task.GetAwaiter().GetResult();
        }

        try
        {
            Wait(runtime.StartAsync().AsTask());
            async Task UseVoiceAsync()
            {
                DemoVoiceData original = await audio.State.CreateVoiceAsync(7);
                var voice = new DemoVoice(original);
                await voice.PlayAsync();
                await voice.StopAsync();
                await voice.DestroyAsync();
                if (!original.Destroyed)
                {
                    throw new InvalidOperationException("Destruction was not applied.");
                }
            }

            Wait(UseVoiceAsync());
            if (args.Contains("--benchmark", StringComparer.Ordinal))
            {
                if (!host)
                {
                    throw new ArgumentException("The allocation benchmark requires --host.");
                }

                ValueTask<DemoVoiceData> creation = audio.State.CreateVoiceAsync(9);
                Task<DemoVoiceData> created = creation.AsTask();
                Wait(created);
                ExecutionBenchmarks.Run(runtime, audio, created.GetAwaiter().GetResult());
            }

            Console.WriteLine($"Host={Environment.CurrentManagedThreadId}, Owner={audio.State.ThreadId}, Updates={audio.State.UpdateCount}, DI={useDi}");
        }
        finally
        {
            Wait(runtime.StopAsync().AsTask());
            provider?.Dispose();
        }
    }
}
```

## DemoBackend

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Execution.Sample;

/// <summary>Declares audio-like operations which all require their creation thread.</summary>
public sealed class DemoBackend
{
    private readonly HashSet<DemoVoiceData> _voices = [];
    private int _threadId;
    private int _updates;
    private bool _initialized;

    /// <summary>Gets the owner thread which performed initialization.</summary>
    public int ThreadId => Volatile.Read(ref _threadId);

    /// <summary>Gets the directly driven update count.</summary>
    public int UpdateCount => Volatile.Read(ref _updates);

    internal void PlayDirect(DemoVoiceData voice) => Play(voice);

    internal void Initialize()
    {
        _threadId = Environment.CurrentManagedThreadId;
        _initialized = true;
    }

    internal DemoVoiceData CreateVoice(int clip)
    {
        VerifyOwner();
        var voice = new DemoVoiceData(this, clip);
        _voices.Add(voice);
        return voice;
    }

    internal void Play(DemoVoiceData voice)
    {
        VerifyVoice(voice);
        voice.Playing = true;
    }

    internal void Stop(DemoVoiceData voice)
    {
        VerifyVoice(voice);
        voice.Playing = false;
    }

    internal void Destroy(DemoVoiceData voice)
    {
        VerifyVoice(voice);
        voice.Playing = false;
        voice.Destroyed = true;
        _voices.Remove(voice);
    }

    internal void Close()
    {
        VerifyOwner();
        foreach (DemoVoiceData voice in _voices)
        {
            voice.Destroyed = true;
            voice.Playing = false;
        }

        _voices.Clear();
        _initialized = false;
    }

    internal void UpdateControl(in UpdateTick tick)
    {
        VerifyOwner();
        _updates++;
    }

    private void VerifyOwner()
    {
        if (!_initialized || _threadId != Environment.CurrentManagedThreadId)
        {
            throw new InvalidOperationException("Demo operations require the device creation thread.");
        }
    }

    private void VerifyVoice(DemoVoiceData voice)
    {
        VerifyOwner();
        if (voice.Owner != this || voice.Destroyed || !_voices.Contains(voice))
        {
            throw new InvalidOperationException("Voice belongs to another device or has been destroyed.");
        }
    }
}
```

## DemoModule

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Execution.Sample;

/// <summary>A parameterless module with generated audio commands and owner-driven updates.</summary>
public sealed class DemoModule : IExecutionModule
{
    private readonly DemoState _state = new(new DemoBackend());
    private DemoState.InitializeWork _initialize;
    private DemoState.CloseWork _close;
    private OwnerKey _owner;
    private UpdateKey _update;

    /// <inheritdoc/>
    public string Name => "Demo";

    /// <summary>Gets the state used for thread and update diagnostics.</summary>
    public DemoState State => _state;

    /// <summary>Gets the host phase in host placement mode.</summary>
    public PhaseKey HostPhase { get; private set; }

    /// <inheritdoc/>
    public void Declare(ModuleBuilder builder)
    {
        _owner = builder.Owner("Device", OwnerRequirement.FixedThread);
        OrderGroupKey group = builder.OrderGroup("Control", _owner);
        WorkOptions Options(WorkAdmission admission) => new() { Target = WorkTarget.On(_owner), OrderGroup = group, Admission = admission };
        _initialize = DemoState.DeclareInitialize(builder, Options(WorkAdmission.Startup));
        _close = DemoState.DeclareClose(builder, Options(WorkAdmission.Cleanup));
        DemoState.DeclareCreateVoice(builder, Options(WorkAdmission.Normal));
        DemoVoice.DeclareDestroy(builder, Options(WorkAdmission.Cleanup));
        DemoVoice.DeclarePlay(builder, Options(WorkAdmission.Normal));
        DemoVoice.DeclareStop(builder, Options(WorkAdmission.Normal));
        _update = _state.DeclareUpdateControl(builder, _owner).Key;
    }

    /// <inheritdoc/>
    public void Configure(ExecutionPlanBuilder builder, OwnerPlacement placement)
    {
        if (placement == OwnerPlacement.Host)
        {
            HostPhase = builder.HostPhase("Control");
            builder.BindHost(_owner, HostPhase);
            builder.DriveOnHost(_update, HostPhase);
        }
        else
        {
            ThreadKey thread = builder.DedicatedThread("Control");
            builder.BindDedicated(_owner, thread);
            builder.DrivePeriodic(_update, new ThreadLoopOptions(TimeSpan.FromMilliseconds(10), 64, TimeSpan.FromMilliseconds(2)));
        }
    }

    /// <inheritdoc/>
    public async ValueTask StartAsync(ModuleContext context, CancellationToken token) => await _initialize.ExecuteAsync(context, _state, token).ConfigureAwait(false);

    /// <inheritdoc/>
    public async ValueTask StopAsync(ModuleContext context) => await _close.ExecuteAsync(context, _state).ConfigureAwait(false);
}
```

## DemoState

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Execution.Sample;

/// <summary>A one-reference sender for the sample backend.</summary>
/// <param name="original">The fully created original instance.</param>
public readonly partial struct DemoState(DemoBackend original)
{
    private readonly DemoBackend _original = original;

    /// <summary>Gets the backend creation thread.</summary>
    public int ThreadId => _original.ThreadId;

    /// <summary>Gets the backend update count.</summary>
    public int UpdateCount => _original.UpdateCount;

    internal void PlayDirect(DemoVoiceData voice) => _original.Play(voice);

    [ExecutionCommand]
    private void InitializeCore() => _original.Initialize();

    [ExecutionCommand]
    private DemoVoiceData CreateVoiceCore(int clip) => _original.CreateVoice(clip);

    [ExecutionCommand]
    private void CloseCore() => _original.Close();

    [ExecutionUpdate]
    private void UpdateControl(in UpdateTick tick) => _original.UpdateControl(in tick);
}
```

## DemoVoice

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Execution.Sample;

/// <summary>A one-reference sender wrapping a fully created backend voice.</summary>
/// <param name="original">The fully created original instance.</param>
public readonly partial struct DemoVoice(DemoVoiceData original)
{
    private readonly DemoVoiceData _original = original;

    [ExecutionCommand]
    private void PlayCore() => _original.Owner.Play(_original);

    [ExecutionCommand]
    private void StopCore() => _original.Owner.Stop(_original);

    [ExecutionCommand]
    private void DestroyCore() => _original.Owner.Destroy(_original);
}
```

## DemoVoiceData

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Execution.Sample;

/// <summary>An owned voice used to verify thread affinity without a native audio dependency.</summary>
public sealed class DemoVoiceData
{
    internal DemoVoiceData(DemoBackend owner, int clip)
    {
        Owner = owner;
        Clip = clip;
    }

    /// <summary>Gets the clip identity.</summary>
    public int Clip { get; }

    /// <summary>Gets a value indicating whether playback was requested on the owner.</summary>
    public bool Playing { get; internal set; }

    /// <summary>Gets a value indicating whether destruction completed.</summary>
    public bool Destroyed { get; internal set; }

    internal DemoBackend Owner { get; }
}
```

## ExecutionBenchmarks

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Execution.Sample;

internal static class ExecutionBenchmarks
{
    internal static void Run(ExecutionRuntime runtime, DemoModule audio, DemoVoiceData original)
    {
        var voice = new DemoVoice(original);
        ValueTask<Unit> result = voice.PlayAsync();
        runtime.RunHostPhase(audio.HostPhase, 64, TimeSpan.FromSeconds(1));
        result.GetAwaiter().GetResult();
        Console.WriteLine("Benchmark timing moved to benchmarks/Core/Lumyte.Execution.Benchmark; use --mode screen or --mode compare there.");
    }
}
```
