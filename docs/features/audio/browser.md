# Audio：ブラウザーで再生する

Web Audioで再生、一時停止、ループ、終了を確認します。

**[ブラウザーで実行](../../../samples/Lumyte.Documentation.Runner/wwwroot/audio/browser/index.html)**（Web Audio対応）

音量を下げてから「Play and verify audio」を押します。結果がボタンの下に表示されます。

音声の開始には利用者の操作が必要です。ブラウザーが再生を許可するまで自動では鳴らしません。

## 手元での実行と検証

## 実行環境と操作

同じRunnerをIDで起動します。表示されたURLを開いてください。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -c Release -- --id features/audio/browser.md#workflow --port 8000
```

Wasmは全例で共有します。手動publishした場合は `wwwroot` 全体を配信し、`/audio/browser/index.html` を開きます。

`mise exec -- dotnet workload install wasm-tools` の後、`mise exec -- dotnet publish samples/Lumyte.Documentation.Runner -p:LumyteSamplePlatform=Browser -m:1 -c Release -o artifacts/audio-browser` で発行します。

`python3 -m http.server --directory artifacts/audio-browser/wwwroot 8000` で配信し、Browser で開始ボタンを押してください。再生・一時停止・ループ・自然終了・所有権などを .NET から検証し、成功時に `Web Audio .NET contracts passed.` と表示します。

自動検証には Python の Playwright をインストールし、Chromium を用意します。`python3 tools/audio/verify_browser.py artifacts/audio-browser/wwwroot` で実行します。システムの Chromium を使う場合は `--chromium /usr/bin/chromium` を指定します。

自動検証は開始ボタンの操作、.NET／JS interop の契約検証、OfflineAudioContext によるステレオ PCM と gain の出力波形、停止後の古い完了通知の拒否を確認します。物理スピーカーの可聴品質は検証しません。

## 実行コード

<!-- lumyte:example id=workflow lane=integration -->
```csharp
await global::Lumyte.Audio.Browser.Sample.Program.InitializeDocumentedSampleAsync();
```

## 補助コード 1

<!-- lumyte:declarations -->
```csharp
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Lumyte.Audio.Abstractions;
using Lumyte.Audio.Samples;

namespace Lumyte.Audio.Browser.Sample;

[SupportedOSPlatform("browser")]
internal static partial class Program
{
    private static WebAudioDevice? _device;
    private static string _report = string.Empty;

    [JSExport]
    internal static string GetReport() => _report;

    [JSExport]
    internal static async Task RunAsync()
    {
        WebAudioDevice device = _device ?? throw new InvalidOperationException("Device not initialized.");
        try
        {
            await device.ResumeOutputAsync();
            using WebAudioDevice other = await WebAudioDevice.CreateAsync("./lumyte-audio.js", 2);
            AudioExercise.Run(device, other);
            using IAudioClip clip = device.CreateClip(new(48000, 1), AudioExercise.Tone(4800));
            using IAudioVoice voice = device.CreateVoice(clip);
            voice.Play();
            await Task.Delay(250);
            device.Update();
            AudioExercise.Equal(voice.State == AudioPlaybackState.Completed, "Natural completion");
            voice.Loop = true;
            voice.Play();
            await Task.Delay(250);
            device.Update();
            AudioExercise.Equal(voice.State == AudioPlaybackState.Playing, "Loop across clip boundary");
            voice.Pause();
            device.Update();
            AudioExercise.Equal(voice.State == AudioPlaybackState.Paused, "Paused loop");
            voice.Play();
            voice.Stop();
            _report = "Web Audio .NET contracts passed.";
        }
        finally
        {
            device.Dispose();
        }
    }

    internal static async Task InitializeDocumentedSampleAsync() => _device = await WebAudioDevice.CreateAsync("./lumyte-audio.js", 2);
}
```
