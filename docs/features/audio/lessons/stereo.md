# ステレオ：左右の値を並べる

左右に別々の信号を入れます。ここではパン用の API ではなく、Clip に渡す前の PCM を自分で並べます。

## Playground

ステレオ出力で「左右を確認」を押すと、前半の低音は左、後半の高音は右から鳴ります。端末がモノラル出力でも、音程の違いを確認できます。

<!-- lumyte:example id=stereo kind=signals -->
```csharp
using Lumyte.Audio.Abstractions;

float[] mono = LessonSounds.Notes(750, 330, 660);
float[] stereo = new float[mono.Length * 2];
for (int i = 0; i < mono.Length; i++)
{
    int channel = i < mono.Length / 2 ? 0 : 1;
    stereo[2 * i + channel] = mono[i];
}
var audio = preview.Audio;
audio.Connect(device =>
{
    var clip = audio.Keep(device.CreateClip(new(48000, 2), stereo));
    var voice = audio.Track("左 → 右", clip, device.CreateVoice(clip));
    audio.PlayButton("左右を確認", voice.Play);
    preview.Button("止める", voice.Stop);
    preview.Text("要素数", () => stereo.Length);
    preview.Text("フレーム数", () => clip.FrameCount);
});
```

<!-- lumyte:verify -->
```csharp
if (stereo.Length != 144000) throw new InvalidOperationException("Stereo length");
for (int i = 0; i < mono.Length; i++)
{
    int left = 2 * i;
    if (stereo[left] != (i < 36000 ? mono[i] : 0) || stereo[left + 1] != (i >= 36000 ? mono[i] : 0)) throw new InvalidOperationException("Channel order");
}
```

## 1 フレームは同じ時刻の左右 1 組

`L0, R0, L1, R1, …` と交互に並べます。先に左全体、次に右全体と並べると意図した時刻で再生されません。ステレオでも `Seek(48000)` は 48 kHz なら 1 秒で、96,000 を渡す必要はありません。

## チャレンジ：左右を入れ替える

<!-- docs:hint -->

配列の長さは変えません。

<!-- docs:answer -->

`stereo[2 * i + (1 - channel)]` に書き込むと、高音が左から聞こえるようになります。

<!-- docs:end -->

次へ：[WAVE の読み込み](wave.md) ／ [オーディオの入口](first.md) ／ [音源の C#](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/LessonSounds.cs)
