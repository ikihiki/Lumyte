# Loop：BGM を途切れさせずに繰り返す

ゲーム中ずっと流す音楽は、毎フレーム再生し直さず、1 つの Voice でループさせます。

## Playground

「再生」を押し、4 秒の境界でバーが折り返すのを確認します。「今回で終わる」でループを外すと、今の周回を最後まで再生します。

<!-- lumyte:example id=loop kind=signals -->
```csharp
using Lumyte.Audio.Abstractions;

float[] samples = LessonSounds.Melody();
var audio = preview.Audio;
audio.Connect(device =>
{
    var clip = audio.Keep(device.CreateClip(new(48000, 1), samples));
    var voice = audio.Track("曲", clip, device.CreateVoice(clip, AudioBus.Music));
    voice.Loop = true;
    audio.PlayButton("再生", voice.Play);
    preview.Button("今回で終わる", () => voice.Loop = false);
    preview.Button("繰り返す", () => voice.Loop = true);
    preview.Button("止める", voice.Stop);
});
```

<!-- lumyte:verify -->
```csharp
if (samples[0] != samples[^1] || samples.Length != 192000) throw new InvalidOperationException("Loop boundary");
```

## 曲の途中でループを切り替える

`Loop` は Voice の設定です。`false` にしても停止命令にはなりません。反対に、再生終了後に `true` にしても勝手には再開しません。Web Audio では再生中の変更時に現在位置を保存し、再生ノードを置き換えます。

対象は Clip 全体です。境界で「プツッ」と聞こえたら、先頭と末尾の波形の差を確認します。この教材では各音の両端を 0 に近づけています。

## チャレンジ：繰り返している曲をすぐ止める

<!-- docs:hint -->

「今回で終わる」はいつ効くでしょう。

<!-- docs:answer -->

即時停止には `Stop()`。次にループさせたくなければ `Loop = false` も設定します。

<!-- docs:end -->

次へ：[終端の扱い](endpoint.md) ／ [オーディオの入口](first.md) ／ [音源の C#](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/LessonSounds.cs)
