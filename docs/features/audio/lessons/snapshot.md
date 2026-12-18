# Update：命令と観測の時点を分ける

音声の時計とゲームの更新は別に進みます。再生直後の `State` が停止でも、命令が失敗したとは限りません。

## Playground

「再生して比較」を押し、固定された 2 行と動くバーを比べてください。途中で「停止して比較」を押すと、今度は逆の違いが見えます。

<!-- lumyte:example id=snapshot kind=signals -->
```csharp
using Lumyte.Audio.Abstractions;

float[] samples = LessonSounds.Melody();
string before = "未測定", after = "未測定";
var audio = preview.Audio;
audio.Connect(device =>
{
    var clip = audio.Keep(device.CreateClip(new(48000, 1), samples));
    var voice = audio.Track("曲", clip, device.CreateVoice(clip, AudioBus.Music));
    void Inspect(Action command)
    {
        device.Update();
        command();
        before = voice.State.ToString();
        device.Update();
        after = voice.State.ToString();
    }
    audio.PlayButton("再生して比較", () => Inspect(voice.Play));
    preview.Button("停止して比較", () => Inspect(voice.Stop));
    preview.Text("命令直後", () => before);
    preview.Text("Update 後", () => after);
});
```

<!-- lumyte:verify -->
```csharp
if (before != "未測定" || after != before || samples.Length != 192000) throw new InvalidOperationException("Before first command");
```

## 値を読んでもバックエンドには問い合わせない

`State` と `FramePosition` は直近の `Update` で取り込んだ値です。音の再生そのものは `Update` 呼び出しの頻度に合わせて進むわけではありません。教材のバーは約 100 ms ごとに再生中の値を取り込みます。2 行はボタンを押した時点の記録なので、自動的には変化しません。

制御と `Update` は Device の所有スレッドで行います。別の処理から依頼する場合は [Execution](../execution.md) へ。

## チャレンジ：再生中にもう一度比較する

<!-- docs:hint -->

`Play` は巻き戻し命令ではありません。

<!-- docs:answer -->

再生中なら両方とも `Playing` です。先頭に戻すときは `Seek(0)` を使います。

<!-- docs:end -->

次へ：[ボイス音量](gain.md) ／ [オーディオの入口](first.md) ／ [音源の C#](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/LessonSounds.cs)
