# Play・Pause・Stop：続きから聴く

プレイ中にメニューを開いたら曲を一時停止し、閉じたら続きから再開します。タイトルに戻るときは先頭に戻します。

## Playground

「再生」→ 2 音目で「一時停止」→「再生」と進みます。途中で「止める」を押すと、バーが左端まで戻ります。

<!-- lumyte:example id=transport kind=signals -->
```csharp
using Lumyte.Audio.Abstractions;

float[] samples = LessonSounds.Melody();
var audio = preview.Audio;
audio.Connect(device =>
{
    var clip = audio.Keep(device.CreateClip(new(48000, 1), samples));
    var voice = audio.Track("曲", clip, device.CreateVoice(clip, AudioBus.Music));
    audio.PlayButton("再生", voice.Play);
    preview.Button("一時停止", voice.Pause);
    preview.Button("止める", voice.Stop);
    preview.Text("先頭からのフレーム", () => voice.FramePosition);
});
```

<!-- lumyte:verify -->
```csharp
if (samples.Length != 4 * LessonSounds.Rate || samples[0] != 0 || samples[^1] != 0) throw new InvalidOperationException("Phrase");
```

## 状態ごとに Play の意味が変わる

- `Paused`：位置を維持しています。`Play()` でその位置から再開します。
- `Stopped`：通常は先頭です。停止後に [Seek](seek.md) していれば指定した位置から始まります。
- `Playing`：重ねて `Play()` を呼んでも位置は戻りません。
- `Completed`：最後まで再生した状態です。次の `Play()` は先頭からです。

画面の「止める」は `voice.Stop()`、枠の「停止」はプレイヤー自体の破棄です。

## チャレンジ：曲を頭からやり直す

<!-- docs:hint -->

一時停止にしても位置は残ります。

<!-- docs:answer -->

「止める」→「再生」の順です。曲をもう一度読み込む必要はありません。

<!-- docs:end -->

次へ：[Seek と再生位置](seek.md) ／ [オーディオの入口](first.md) ／ [音源の C#](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/LessonSounds.cs)
