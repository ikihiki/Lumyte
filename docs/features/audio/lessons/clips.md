# Clip と Voice：音源を共有する

同じ曲を、先頭と後半から聴き比べます。2 つの再生位置が必要でも、PCM を 2 回コピーする必要はありません。

## Playground

「前半」→「後半」の順に押し、A を止めてください。B は止まりません。B は起動時から 96,000 フレームに待機しています。

<!-- lumyte:example id=clips kind=signals -->
```csharp
using Lumyte.Audio.Abstractions;

float[] samples = LessonSounds.Melody();
long Half(long frames) => frames / 2;
var audio = preview.Audio;
audio.Connect(device =>
{
    var clip = audio.Keep(device.CreateClip(new(48000, 1), samples));
    var a = audio.Track("A", clip, device.CreateVoice(clip));
    var b = audio.Track("B", clip, device.CreateVoice(clip));
    b.Seek(Half(clip.FrameCount));
    audio.PlayButton("前半", a.Play);
    audio.PlayButton("後半", () => { b.Seek(Half(clip.FrameCount)); b.Play(); });
    preview.Button("A を止める", a.Stop);
    preview.Button("B を止める", b.Stop);
});
```

<!-- lumyte:verify -->
```csharp
if (Half(samples.Length) != 96000) throw new InvalidOperationException("Half clip");
```

## 参照と所有権

`a` と `b` は同じ Clip を借りますが、位置・音量・ループは別です。Voice を変数に代入しただけでは別の再生役になりません。`CreateVoice` は Clip を作った Device に対して呼びます。停止しただけの Voice も Clip を借りているので、2 つとも `Dispose` してから Clip を返します。

## チャレンジ：後半から始まるのはなぜ？

<!-- docs:hint -->

`Seek` の引数の単位に注目します。

<!-- docs:answer -->

4 秒 × 48,000 フレーム/秒の半分は 96,000 です。`Seek` は再生を開始しないので、位置を選んでから `Play` します。

<!-- docs:end -->

次へ：[PCM と時間](pcm.md) ／ [オーディオの入口](first.md) ／ [音源の C#](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/LessonSounds.cs)
