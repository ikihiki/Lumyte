# Gain：音量を変える

ミュートは「聞こえなくする」操作、一時停止は「時間を止める」操作です。曲を流したまま、音量だけを変えます。

## Playground

「再生」→「音量」を 0 にしてもバーは動きます。数秒後に 60 に戻すと、曲の続きが聴こえます。次は「一時停止」を押して比べます。

<!-- lumyte:example id=gain kind=signals -->
```csharp
using Lumyte.Audio.Abstractions;

float[] samples = LessonSounds.Melody();
int volume = 40;
float Gain(int percent) => percent / 100f;
var audio = preview.Audio;
audio.Connect(device =>
{
    var clip = audio.Keep(device.CreateClip(new(48000, 1), samples));
    var voice = audio.Track("曲", clip, device.CreateVoice(clip, AudioBus.Music));
    voice.Loop = true;
    audio.Slider(nameof(volume), "音量 (%)", volume, 100,
        n => voice.Gain = Gain(n));
    audio.PlayButton("再生", voice.Play);
    preview.Button("一時停止", voice.Pause);
    preview.Button("止める", voice.Stop);
});
```

<!-- lumyte:verify -->
```csharp
if (Gain(0) != 0 || Gain(25) != 0.25f || Gain(volume) != 0.4f || Gain(100) != 1) throw new InvalidOperationException("Gain");
```

## 音の振幅に掛ける係数

`Gain` は 0 から 1 までの有限値です。50% は振幅に 0.5 を掛けるという意味で、耳に届く大きさが半分とは限りません。`50 / 100` は整数除算で 0 になるため、`100f` を使っています。

設定を次回に引き継ぐには [音量の保存](../../resources/settings.md) へ。

## チャレンジ：開始時の音量を 25% にする

<!-- docs:hint -->

音量を変えてから C# を開きます。

<!-- docs:answer -->

`int volume = 25;` になり、`voice.Gain` は 0.25 になります。リセットすると教材の初期値に戻ります。

<!-- docs:end -->

次へ：[ミキサー](mixer.md) ／ [オーディオの入口](first.md) ／ [音源の C#](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/LessonSounds.cs)
