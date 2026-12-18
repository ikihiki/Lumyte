# PCM：サンプルレートと時間

48,000 個のモノラルの値を、毎秒 48,000 個と毎秒 24,000 個の 2 通りで読みます。音が低くなったとき、長さも変わるかを確かめます。

## Playground

「48 kHz」を最後まで聴いてから「24 kHz」を押します。同じ 2 音が 1 秒と 2 秒で鳴ります。終わりのフレーム数は同じです。

<!-- lumyte:example id=pcm kind=signals -->
```csharp
using Lumyte.Audio.Abstractions;

float[] samples = LessonSounds.Notes(500, 440, 660);
double Seconds(AudioFormat format) =>
    (double)samples.Length / format.Channels / format.SampleRate;
var audio = preview.Audio;
audio.Connect(device =>
{
    IAudioVoice Make(int rate, string name)
    {
        var format = new AudioFormat(rate, 1);
        var clip = audio.Keep(device.CreateClip(format, samples));
        preview.Text(name, () => Seconds(format) + " 秒");
        return audio.Track(name, clip, device.CreateVoice(clip));
    }
    var normal = Make(48000, "原音");
    var low = Make(24000, "半速");
    audio.PlayButton("48 kHz", () => { low.Stop(); normal.Play(); });
    audio.PlayButton("24 kHz", () => { normal.Stop(); low.Play(); });
    preview.Button("止める", () => { normal.Stop(); low.Stop(); });
});
```

<!-- lumyte:verify -->
```csharp
if (Seconds(new(48000, 1)) != 1 || Seconds(new(24000, 1)) != 2 || Seconds(new(48000, 2)) != 0.5) throw new InvalidOperationException("Duration");
```

## これはサンプルレート変換ではない

ここでは値の列を変更せず、あえて異なるレートを指定しています。440 Hz の音は半速で 220 Hz になります。元の音程と長さを保つには、レートだけを書き換えずデータもリサンプリングします。

`CreateClip` には正のレート、1 または 2 チャンネル、空ではなくフレーム境界で終わる有限の `float` 列を渡します。出力可能なレートはバックエンドの制約も受けます。

## チャレンジ：ステレオ 48,000 要素の長さを求める

<!-- docs:hint -->

左右で 1 フレームです。

<!-- docs:answer -->

48,000 ÷ 2 ÷ 48,000 = 0.5 秒です。整数除算では端数が消えるので先に `double` にします。

<!-- docs:end -->

次へ：[左右チャンネル](stereo.md) ／ [オーディオの入口](first.md) ／ [音源の C#](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/LessonSounds.cs)
