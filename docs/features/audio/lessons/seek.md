# Seek：好きな位置から聴く

リズム練習のように、聴きたい小節にジャンプします。再生モードと再生位置を別々に指定できるのがポイントです。

## Playground

初期値は 0 ms。「移動先」を 2,000 ms にして停止中のバーを確認し、「再生」を押します。「一時停止」中にも同じ操作を試してください。つまみは最後に選んだ**移動先**で、現在位置は上のバーです。

<!-- lumyte:example id=seek kind=signals -->
```csharp
using Lumyte.Audio.Abstractions;

float[] samples = LessonSounds.Melody();
int startMs = 0;
long Frame(int ms, int rate) => (long)ms * rate / 1000;
var audio = preview.Audio;
audio.Connect(device =>
{
    var clip = audio.Keep(device.CreateClip(new(48000, 1), samples));
    var voice = audio.Track("曲", clip, device.CreateVoice(clip, AudioBus.Music));
    audio.Slider(nameof(startMs), "移動先 (ms)", startMs, 4000,
        ms => { startMs = ms; voice.Seek(Frame(ms, clip.Format.SampleRate)); });
    audio.PlayButton("再生", voice.Play);
    preview.Button("一時停止", voice.Pause);
    preview.Button("止める", voice.Stop);
    preview.Button("指定位置へ", () => voice.Seek(Frame(startMs, clip.Format.SampleRate)));
});
```

<!-- lumyte:verify -->
```csharp
if (Frame(startMs, 48000) != 0 || Frame(125, 48000) != 6000 || Frame(4000, 48000) != samples.Length || Frame(120000, 48000) != 5760000) throw new InvalidOperationException("Frame conversion");
```

## 整数除算を最後にする

`Seek` の単位はバイトでもミリ秒でもなく PCM フレームです。最初に `ms / 1000` を計算すると 500 ms が 0 に切り捨てられます。先に `long` にして掛け算を行います。

再生中ならすぐ移動し、一時停止中・停止中は位置だけ変わります。終端まで動かすと [ループの有無](endpoint.md) で結果が分かれます。

## チャレンジ：125 ms に移動する

<!-- docs:hint -->

1 秒に 48,000 フレームです。

<!-- docs:answer -->

6,000 フレームになります。停止後に「指定位置へ」を押すと、同じ位置を再指定できます。

<!-- docs:end -->

次へ：[繰り返し再生](loop.md) ／ [オーディオの入口](first.md) ／ [音源の C#](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/LessonSounds.cs)
