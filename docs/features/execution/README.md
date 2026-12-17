# Execution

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

ここではホスト自身が処理を進める協調実行を選びます。準備だけでは仕事は実行されません。
実際に開始・停止まで行う例は[ブラウザーの音声処理](../audio/execution-browser.md)で試せます。

複数の仕事をどの順番で動かすかは[パイプライン](../pipelines/README.md)、実行中の状態を収集する方法は[診断](../diagnostics/README.md)に進みます。

## 手元での実行と検証

所有スレッド上にbackendを作成し、生成されたコマンドを配送します。GPUやAudioデバイスは使用しません。

## 実行環境と操作

引数なしのDemoModuleを登録し、所有スレッド上で初期化・voice生成・Play／Stop／Destroy・周期更新・解放を行うサンプル。DemoVoiceは元のDemoVoiceDataへの参照一本を持つreadonly structで、実際のOpenALを使わず、作成threadと寿命の制約を検証する。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/execution/README.md#workflow
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/execution/README.md#workflow --di
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/execution/README.md#workflow --host
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/execution/README.md#workflow --host --di
```

既定では専用threadを使い、`--host` は同じ役割をHostへ統合してCooperativeで動かす。これはBrowserのmanaged実行方式を通常の.NET上で確認する経路であり、WasmやWebAudioを起動するサンプルではない。

DIの登録は次の2行。Runtimeはmodule一覧を受け取り、定義を収集する。

```csharp
services.AddSingleton<IExecutionModule, DemoModule>();
services.AddSingleton<ExecutionRuntime>();
```

[Program.cs](README.md)は固定HostでPrepareし、Pumpを回しながらStartとStopを観測する。生成・制御は外側のasync workflowから送り、実体の生成完了を待つ。providerの破棄はStop成功後に行う。[DemoModule.cs](README.md)は物理配置と10msの制御更新周期を宣言し、[DemoState.cs](README.md)と[DemoVoice.cs](README.md)のCoreメソッドからラッパー自身の送信APIが生成される。

### ベンチマーク

```sh
dotnet run --project build -c Release -- --target Benchmark --benchmark-area core --benchmark-project Lumyte.Execution --benchmark-mode screen
```

Linux x64のNative AOTでも、DI有無とHost／専用threadの4構成を起動から終了まで確認した。

```sh
dotnet publish samples/Lumyte.Documentation.Runner -c Release -r linux-x64 -p:PublishAot=true
```

専用threadのwake遅延・p99、実Audio deviceの性能、全threadの割当、Native AOT／Wasmの性能はこの計測の対象外。繰り返し測定の生データと環境を保存し、最適化の判断には別環境の結果も使う。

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
