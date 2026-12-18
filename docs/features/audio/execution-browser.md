# Audio：ブラウザーで再生処理を実行する

音声操作をExecution経由で実行し、終了までの結果を確認します。

**[ブラウザーで実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/audio/execution-browser/index.html)**（Web Audio対応）

音量を下げてから「Play and verify audio」を押し、結果が表示されるまで待ちます。

まず音声だけを試すなら[Web Audioの再生](browser.md)が短い例です。

## 何を確認しているか

[Seek の見本](lessons/seek.md) と同じ処理を、所有スレッドへ送る命令に置き換えています。Web Audio の出力許可だけはボタンを押したときに直接要求し、その後に通常の処理を進めます。

- 停止中に 1,200 フレームへ移動しても停止したままです。
- 再生を一時停止して 2,400 フレームへ移動しても、勝手には再生しません。
- ループを有効にして終端を指定すると 0 に戻ります。

各操作の後に `RefreshAsync` を待ちます。短時間で一時停止・停止まで進むため、聴き比べる目的には [ページ内プレイヤー](lessons/transport.md) が向いています。

## 手元での実行と検証

## 実行環境と操作

同じRunnerをIDで起動します。表示されたURLを開いてください。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/audio/execution-browser.md#workflow --port 8000
```

Wasmは全例で共有します。手動publishした場合は `wwwroot` 全体を配信し、`/audio/execution-browser/index.html` を開きます。

```sh
dotnet workload install wasm-tools
dotnet publish samples/Lumyte.Documentation.Runner -p:LumyteSamplePlatform=Browser -m:1 -c Release -o artifacts/audio-execution-browser
```

公開先wwwrootをHTTPで配信し、ボタンを押します。実際のWebAudioDeviceをHost上で非同期生成し、同じHostでclip・voice生成、再生、一時停止、停止、解放を配送します。専用スレッドとThreadPoolは使用しません。

ユーザー操作でResumeOutputAsyncを直接開始し、その完了まではAudioの通常phaseを止めます。起動・終了のPumpとブラウザのイベントループは継続します。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
await global::Lumyte.Audio.Execution.Browser.Sample.Program.InitializeDocumentedSampleAsync();
```

## 補助コード 1

<!-- lumyte:declarations -->
```csharp
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Lumyte.Audio.Abstractions;
using Lumyte.Execution;

namespace Lumyte.Audio.Execution.Browser.Sample;

[SupportedOSPlatform("browser")]
internal static partial class Program
{
    private static readonly BrowserDeviceFactory _factory = new();
    private static readonly AudioModule _audio = new(_factory);
    private static readonly ExecutionRuntime _runtime = new([_audio]);
    private static bool _resumePending;
    private static bool _finished;
    private static string _report = string.Empty;

    [JSExport]
    internal static string GetReport() => _report;

    [JSExport]
    internal static async Task RunAsync()
    {
        try
        {
            // Start resume directly during the gesture, before yielding or queueing commands.
            _resumePending = true;
            await _factory.Device!.ResumeOutputAsync();
            _resumePending = false;
            float[] pcm = new float[48000];
            for (int i = 0; i < pcm.Length; i++)
            {
                pcm[i] = (float)(0.1 * Math.Sin(i * 2 * Math.PI * 440 / 48000));
            }

            using AudioDeviceLease lease = await _audio.Devices.AcquireAsync();
            AudioDevice device = lease.Device;
            AudioClip clip = await device.CreateClipAsync(new AudioFormat(48000, 1), pcm);
            AudioVoice voice = await clip.CreateVoiceAsync(AudioBus.Effects);
            await voice.SeekAsync(1200);
            await device.RefreshAsync();
            if (voice.State != AudioPlaybackState.Stopped || voice.FramePosition != 1200)
            {
                throw new InvalidOperationException("Seeking the stopped Browser voice changed playback or lost its frame position.");
            }

            await voice.PlayAsync();
            await voice.PauseAsync();
            await voice.SeekAsync(2400);
            await device.RefreshAsync();
            if (voice.State != AudioPlaybackState.Paused || voice.FramePosition != 2400)
            {
                throw new InvalidOperationException("Seeking the paused Browser voice changed playback or lost its frame position.");
            }

            await voice.SetLoopAsync(true);
            await voice.SeekAsync(pcm.Length);
            await device.RefreshAsync();
            if (voice.State != AudioPlaybackState.Paused || voice.FramePosition != 0)
            {
                throw new InvalidOperationException("Seeking the looping Browser voice to its end did not wrap to frame zero.");
            }

            await voice.PlayAsync();
            await voice.StopAsync();
            await device.RefreshAsync();
            if (voice.State != AudioPlaybackState.Stopped || voice.FramePosition != 0)
            {
                throw new InvalidOperationException("Stopping the Browser voice did not reset its frame position.");
            }

            await voice.DestroyAsync();
            await clip.DestroyClipAsync();
            _report = "WebAudio typed playback and Seek commands passed on the single Host thread.";
        }
        finally
        {
            _resumePending = false;
            await _runtime.StopAsync();
            _finished = true;
        }
    }

    internal static async Task InitializeDocumentedSampleAsync()
    {
        _runtime.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.Cooperative, 1, new ExecutionOptions());
        Task startup = _runtime.StartAsync().AsTask();
        while (!startup.IsCompleted)
        {
            _runtime.PumpHostLifecycle(64, TimeSpan.FromMilliseconds(2));
            await Task.Delay(1);
        }

        await startup;
        _ = PumpAsync();
    }

    private static async Task PumpAsync()
    {
        while (!_finished)
        {
            _runtime.PumpHostLifecycle(64, TimeSpan.FromMilliseconds(2));
            if (!_resumePending && _runtime.Status is ExecutionStatus.Running or ExecutionStatus.Quiescing)
            {
                _runtime.RunHostPhase(_audio.HostPhase, 64, TimeSpan.FromMilliseconds(2));
            }

            await Task.Delay(1);
        }
    }
}
```

## 補助コード 2

<!-- lumyte:declarations -->
```csharp
using System.Runtime.Versioning;
using Lumyte.Audio.Abstractions;
using Lumyte.Audio.Browser;

namespace Lumyte.Audio.Execution.Browser.Sample;

[SupportedOSPlatform("browser")]
internal sealed class BrowserDeviceFactory : IAudioDeviceFactory
{
    internal WebAudioDevice? Device { get; private set; }

    /// <inheritdoc/>
    public async Task<IAudioDevice> CreateAsync()
    {
        Device = await WebAudioDevice.CreateAsync("./lumyte-audio.js");
        return Device;
    }
}
```
