# クロスフェード：2 曲を切り替える

屋外から洞窟へ移ったときに、前の曲を小さくしながら次の曲を大きくします。ここでは時刻の代わりに手で進行度を指定します。

## Playground

「2 曲を開始」を押し、つまみを 0 → 50 → 100 と動かします。片方が無音でも両方のバーが進むので、戻したときは途中から聴こえます。

<!-- lumyte:example id=crossfade kind=signals -->
```csharp
using Lumyte.Audio.Abstractions;

float[] outside = LessonSounds.Melody();
float[] cave = LessonSounds.Bass();
int blend = 0;
(float A, float B) Mix(int n) => (1 - n / 100f, n / 100f);
var audio = preview.Audio;
audio.Connect(device =>
{
    IAudioVoice Music(string label, float[] data)
    {
        var clip = audio.Keep(device.CreateClip(new(48000, 1), data));
        return audio.Track(label, clip, device.CreateVoice(clip, AudioBus.Music));
    }
    var a = Music("屋外", outside);
    var b = Music("洞窟", cave);
    a.Loop = b.Loop = true;
    audio.Slider(nameof(blend), "洞窟への進行度 (%)", blend, 100,
        n => (a.Gain, b.Gain) = Mix(n));
    audio.PlayButton("2 曲を開始", () => { a.Play(); b.Play(); });
    preview.Button("両方止める", () => { a.Stop(); b.Stop(); });
});
```

<!-- lumyte:verify -->
```csharp
if (Mix(blend) != (1, 0) || Mix(25) != (0.75f, 0.25f) || Mix(100) != (0, 1) || outside.Length != cave.Length) throw new InvalidOperationException("Blend");
```

## 進み具合と音量の関係

ここでは A = 1 − t、B = t の線形補間です。合計は 1 でも、知覚上の音量が一定になる保証はありません。2 回の `Play` もサンプル単位の同期を保証しません。

自動化する場合は [アニメーションの値](../../animation/player.md) を 0〜1 に収めて両方の `Gain` へ渡します。切り替え後に戻らない曲は停止・解放し、無音の Voice を残さないようにします。

## チャレンジ：屋外を洞窟の 3 倍の倍率にする

<!-- docs:hint -->

2 つの倍率の合計は 1 です。

<!-- docs:answer -->

つまみを 25 にすると、屋外 0.75、洞窟 0.25 です。

<!-- docs:end -->

次へ：[ポーズメニュー](game.md) ／ [オーディオの入口](first.md) ／ [音源の C#](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/LessonSounds.cs)
