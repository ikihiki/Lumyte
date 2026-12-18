# Audio：ブラウザーで再生する

Web Audio で音を出すには、ブラウザーの再生許可と出力デバイスの準備が必要です。

## 効果音を鳴らす

[コイン音の Playground](lessons/first.md)で「実行」を押し、端末の音量を下げてから「再生」を押します。WebGPU は不要です。

- 途中から続きを聴くには [一時停止と停止](lessons/transport.md) を比べます。
- BGM を繰り返すには [ループ](lessons/loop.md) をオンにして、[音量](lessons/gain.md) を調整します。

`CreateClip` は音のデータを用意し、`CreateVoice` が再生位置や音量を持ちます。効果音を重ねるなら同じクリップから複数のボイスを作ります。BGM をループするときは毎フレーム `Play` を呼ぶのではなく、ボイスの `Loop` を設定します。終了時にはボイス、クリップ、デバイスの順に解放します。

[ゲームで取得を判定する](../game/collection.md) ／ [音量を保存する](../resources/settings.md) ／ [処理を別の実行基盤へ渡す](execution-browser.md) ／ [OpenAL で鳴らす](openal.md)

## 音が出ないとき

- 出力が `Suspended` のときは、クリックから `ResumeOutputAsync` を開始します。音源のダウンロードなどを先に待つと、ユーザー操作として扱われないことがあります。モジュールの準備は先に済ませます。
- 位置が進む場合は、タブのミュート、端末の出力先、[3 段階の音量](lessons/mixer.md) を確認します。`Unavailable` なら [出力を作り直します](recovery.md)。

## ブラウザーに置くもの

`WebAudioDevice.CreateAsync` には配信した [lumyte-audio.js](../../../src/Audio/Lumyte.Audio.Browser/wwwroot/lumyte-audio.js) の URL を渡します。相対指定はブラウザーで開いたページが基準です。別のパスにあるモジュールから呼ぶ場合は絶対 URL に変換して渡します。

PCM は Clip 作成時に Web Audio の AudioBuffer へコピーされます。再開や [再生位置の変更](lessons/seek.md) ではブラウザー側の再生ノードが置き換わりますが、アプリが Voice を作り直す必要はありません。

## 手元での実行と検証

[Web Audio の自動検証を開く](../../../samples/Lumyte.Documentation.Runner/wwwroot/audio/browser/index.html)と、短いテスト音で再生・終了・ループなどの契約を確認できます。音量を下げてから開始ボタンを押してください。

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
        WebAudioDevice device = _device ??= await WebAudioDevice.CreateAsync("./lumyte-audio.js", 2);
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
            _device = null;
        }
    }

    internal static async Task InitializeDocumentedSampleAsync() => _device = await WebAudioDevice.CreateAsync("./lumyte-audio.js", 2);
}
```
