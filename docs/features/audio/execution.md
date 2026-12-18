# AudioとExecution

[ブラウザー版を実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/audio/execution-browser/index.html) ／ [Audio：ブラウザーで再生処理を実行する](execution-browser.md)

ブラウザー版は音声操作をExecution経由で実行し、終了までの結果を確認します。下のローカル版とは実行環境が異なります。

実際のbackendを使用します。必要なnative library／driverがなければ失敗し、別のbackendへは切り替えません。

## いつ Execution が必要か

[直接操作](lessons/transport.md) は同じスレッドで生成・再生・更新・解放を完結できる場合に向いています。ゲームの更新や非同期ロードの続きから音声を操作する場合は、`AudioModule` が所有する Device に処理を依頼します。

1. `ExecutionRuntime` の起動後に `audio.Devices.AcquireAsync()` で Device の世代を取得します。
2. `CreateClipAsync` → `CreateVoiceAsync` → `PlayAsync` と進みます。最後の待機は **再生開始命令の完了** で、曲の自然終了ではありません。
3. 最新の位置や状態が必要なときは `RefreshAsync()` の後に読みます。Clip の直接所有なら `DestroyAsync` で Voice を破棄し、`DestroyClipAsync`、Device の Lease 返却へ進みます。[Manager 所有の Clip](resources.md) は直接破棄しません。

## 専用スレッドと Host

専用スレッドでは音声側が実行を進めます。Host 配置ではアプリが処理を取り出すため、同じスレッドで同期的に結果を待つと、待っている処理自体が進みません。準備中や終了中も Pump を続けます。ブラウザーでは [Host 版](execution-browser.md) を使います。

## 手元での実行と検証

## 実行環境と操作

OpenAL Softをインストールし、次の各構成を実行します。`--host`なしでは専用スレッド、`--host`ありでは単一スレッドへ統合します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -- --id features/audio/execution.md#workflow
dotnet run --project samples/Lumyte.Documentation.Runner -- --id features/audio/execution.md#workflow --di
dotnet run --project samples/Lumyte.Documentation.Runner -- --id features/audio/execution.md#workflow --host
dotnet run --project samples/Lumyte.Documentation.Runner -- --id features/audio/execution.md#workflow --host --di
```

CIでは`ALSOFT_DRIVERS=null`を設定します。実際のOpenAL context・buffer・sourceを使用し、再生・一時停止・停止の状態、clipの借用中解放拒否、voice→clipの解放、型付きbatchの順序、backendの状態を呼び出し元スレッドで取得を検証します。

所有Hostは起動・生成・終了の非同期待機中もPumpを継続します。DI登録時はデバイスを開かず、ExecutionRuntimeの起動で初めて所有スレッド上で生成します。

現行Silk.NETのloaderがIL3000／IL3002を出すため、この実OpenALサンプルのNativeAOT公開は未対応です。CoreのNativeAOT検証とは区別します。

## 実行コード

<!-- lumyte:example id=workflow -->
```csharp
global::Lumyte.Audio.Execution.Sample.Program.Run(args);
```

## 実行するコード

<!-- lumyte:declarations -->
```csharp
using System.Diagnostics;
using Lumyte.Audio.Abstractions;
using Lumyte.Execution;
using Microsoft.Extensions.DependencyInjection;

namespace Lumyte.Audio.Execution.Sample;

internal static class Program
{
    internal static void Run(string[] args)
    {
        bool host = args.Contains("--host", StringComparer.Ordinal);
        bool useDi = args.Contains("--di", StringComparer.Ordinal);
        ServiceProvider? provider = null;
        AudioModule audio;
        ExecutionRuntime runtime;
        if (useDi)
        {
            var services = new ServiceCollection();
            services.AddSingleton<IExecutionModule, AudioModule>();
            services.AddSingleton<ExecutionRuntime>();
            provider = services.BuildServiceProvider();
            runtime = provider.GetRequiredService<ExecutionRuntime>();
            audio = provider.GetServices<IExecutionModule>().OfType<AudioModule>().Single();
        }
        else
        {
            audio = new AudioModule();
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
            Task<AudioDeviceLease> acquire = audio.Devices.AcquireAsync().AsTask();
            Wait(acquire);
            using AudioDeviceLease lease = acquire.Result;
            AudioDevice device = lease.Device;
            if ((device.OwnerThreadId == Environment.CurrentManagedThreadId) != host)
            {
                throw new InvalidOperationException("The audio owner placement is incorrect.");
            }

            async Task UseVoiceAsync()
            {
                float[] pcm = new float[4800];
                for (int i = 0; i < pcm.Length; i++)
                {
                    pcm[i] = (float)(0.1 * Math.Sin(i * 2 * Math.PI * 440 / 48000));
                }

                AudioClip clip = await device.CreateClipAsync(new AudioFormat(48000, 1), pcm);
                AudioVoice voice = await clip.CreateVoiceAsync(AudioBus.Effects);
                try
                {
                    await clip.DestroyClipAsync();
                    throw new InvalidOperationException("Borrowed clip destruction succeeded.");
                }
                catch (InvalidOperationException error) when (error.Message != "Borrowed clip destruction succeeded.")
                {
                }

                await voice.PlayAsync();
                await voice.PauseAsync();
                await device.RefreshAsync();
                if (voice.State != AudioPlaybackState.Paused)
                {
                    throw new InvalidOperationException("Real backend is not paused.");
                }

                await voice.SetGainAsync(0.5f);
                await voice.SetLoopAsync(true);
                await voice.PlayAsync();
                await device.RefreshAsync();
                if (voice.State != AudioPlaybackState.Playing)
                {
                    throw new InvalidOperationException("Real backend is not playing.");
                }

                using (var batch = new CommandBatch(3))
                {
                    voice.AddSetGainTo(batch, 0.25f);
                    voice.AddPlayTo(batch);
                    voice.AddStopTo(batch);
                    if (runtime.Submit(batch, out CommandRun? run) != CommandEnqueueStatus.Accepted || run is null)
                    {
                        throw new InvalidOperationException("Audio batch was rejected.");
                    }

                    using (run)
                    {
                        await run.Completion;
                        run.ThrowIfFailed();
                    }
                }

                await voice.StopAsync();
                await device.RefreshAsync();
                if (voice.State != AudioPlaybackState.Stopped)
                {
                    throw new InvalidOperationException("Real backend is not stopped.");
                }

                await voice.DestroyAsync();
                await clip.DestroyClipAsync();

                Console.WriteLine($"Real OpenAL controls passed; Host={host}, DI={useDi}");
            }

            Wait(UseVoiceAsync());
        }
        finally
        {
            Wait(runtime.StopAsync().AsTask());
            provider?.Dispose();
        }
    }
}
```
