# 重ね鳴らし：同じ効果音を連打する

次の音を鳴らしたいのに前の音が残っているとき、同じ Voice を使うか、別の Voice を使うかで結果が変わります。

## Playground

「A を再生」を連打すると、最初の音がそのまま進みます。今度は「A を再生」のすぐ後に「B を再生」を押します。2 本のバーのずれを見てください。

<!-- lumyte:example id=overlap kind=signals -->
```csharp
using Lumyte.Audio.Abstractions;

float[] samples = LessonSounds.Notes(400, 392, 494, 587, 784);
var audio = preview.Audio;
audio.Connect(device =>
{
    var clip = audio.Keep(device.CreateClip(new(48000, 1), samples));
    var a = audio.Track("A", clip, device.CreateVoice(clip));
    var b = audio.Track("B", clip, device.CreateVoice(clip));
    audio.PlayButton("A を再生", a.Play);
    audio.PlayButton("B を再生", b.Play);
    audio.PlayButton("A を頭から", () => { a.Stop(); a.Play(); });
    preview.Button("両方止める", () => { a.Stop(); b.Stop(); });
});
```

<!-- lumyte:verify -->
```csharp
if (samples.Length != 76800 || samples.Any(s => Math.Abs(s) > 0.1f)) throw new InvalidOperationException("Headroom");
```

## 3 つの発音方針

- 鳴っている間は無視する：同じ Voice に `Play()`。長い通知音の二重発音を避けます。
- 前の音を切って鳴らす：`Stop()` → `Play()`。カーソル移動のように新しい操作を優先します。
- 余韻を残す：次の Voice で `Play()`。何個まで同時に鳴らすかはアプリで決めます。

同時再生では信号が加算されるため、1 音ずつは小さくても重なると大きくなります。

## チャレンジ：A だけを頭からやり直す

<!-- docs:hint -->

2 本が同時に進む間に操作します。

<!-- docs:answer -->

「A を頭から」を押します。Clip を作り直さないので B の位置は変わりません。

<!-- docs:end -->

次へ：[ボイスの再利用](pool.md) ／ [オーディオの入口](first.md) ／ [音源の C#](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/LessonSounds.cs)
