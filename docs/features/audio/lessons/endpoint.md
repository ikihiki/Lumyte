# 終端：再生終了と停止を見分ける

曲を最後まで聴いた人だけに次の曲を案内したいとき、単なる「再生中ではない」では一時停止も拾ってしまいます。

## Playground

「再生」→「終端へ」で「再生終了」を確認。次に「止める」→「終端へ」で停止のまま右端にいることを確認します。「ループ切替」でオンにしてから、もう一度「終端へ」を押してください。

<!-- lumyte:example id=endpoint kind=signals -->
```csharp
using Lumyte.Audio.Abstractions;

float[] samples = LessonSounds.Melody();
bool Finished(AudioPlaybackState state) => state == AudioPlaybackState.Completed;
var audio = preview.Audio;
audio.Connect(device =>
{
    var clip = audio.Keep(device.CreateClip(new(48000, 1), samples));
    var voice = audio.Track("曲", clip, device.CreateVoice(clip, AudioBus.Music));
    audio.PlayButton("再生", voice.Play);
    preview.Button("一時停止", voice.Pause);
    preview.Button("止める", voice.Stop);
    preview.Button("終端へ", () => voice.Seek(clip.FrameCount));
    preview.Button("ループ切替", () => voice.Loop = !voice.Loop);
    preview.Text("次の曲を案内", () => Finished(voice.State) ? "はい" : "いいえ");
});
```

<!-- lumyte:verify -->
```csharp
if (Finished(AudioPlaybackState.Paused) || Finished(AudioPlaybackState.Stopped) || !Finished(AudioPlaybackState.Completed)) throw new InvalidOperationException("Completion");
```

## `FrameCount` は範囲内の特別な値

- 非ループの再生中なら `Completed`。停止・一時停止ならその状態を保ち、次の `Play` で完了します。
- ループ時の `Seek(clip.FrameCount)` は先頭を指定します。
- `Completed` から途中へ戻すと `Stopped`。再開には `Play` が必要です。

終端へ明示的に飛ばした場合も `Completed` にできるので、最後まで実時間で聴いた証明にはなりません。次の曲を一度だけ起動するには前回状態と比べて遷移を検出します。

## チャレンジ：一時停止で次の曲が始まる不具合を直す

<!-- docs:hint -->

`State != Playing` は何を含むでしょう。

<!-- docs:answer -->

`device.Update()` 後に `State == AudioPlaybackState.Completed` を判定します。

<!-- docs:end -->

次へ：[状態の観測](snapshot.md) ／ [オーディオの入口](first.md) ／ [音源の C#](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/LessonSounds.cs)
