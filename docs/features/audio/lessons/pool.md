# ボイスプール：発音数を制限する

敵が次々に登場する場面で、毎回 Voice を増やさず、最初に用意した 2 本を順番に使います。これはアプリ側の割り当て規則です。

## Playground

「鳴らす」を 2 秒以内に 3 回押します。割り当て履歴は A → B → A。3 回目には A の位置だけが 0 に戻り、B の音は続きます。

<!-- lumyte:example id=pool kind=signals -->
```csharp
using Lumyte.Audio.Abstractions;

float[] samples = LessonSounds.Notes(500, 392, 494, 587, 784);
int next = 0;
int Take() { int index = next; next = (next + 1) % 2; return index; }
var audio = preview.Audio;
audio.Connect(device =>
{
    var clip = audio.Keep(device.CreateClip(new(48000, 1), samples));
    IAudioVoice[] pool = [
        audio.Track("A", clip, device.CreateVoice(clip)),
        audio.Track("B", clip, device.CreateVoice(clip))
    ];
    var history = new Queue<string>();
    audio.PlayButton("鳴らす", () =>
    {
        int i = Take();
        pool[i].Stop();
        pool[i].Play();
        if (history.Count == 6) history.Dequeue();
        history.Enqueue(i == 0 ? "A" : "B");
    });
    preview.Button("両方止める", () => { foreach (var v in pool) v.Stop(); });
    preview.Text("割り当て", () => string.Join(" → ", history));
});
```

<!-- lumyte:verify -->
```csharp
if (Take() != 0 || Take() != 1 || Take() != 0 || Take() != 1) throw new InvalidOperationException("Pool order");
```

## 停止と解放は違う

`maxVoices` は Device に同時に存在できる Voice の上限です。`Stop()` しても枠は空かず、上限を超えた `CreateVoice` は失敗します。この例は確保した 2 本を保持するので、連打しても本数は増えません。

固定の順番では空きがあっても音を切る場合があります。余韻を優先するなら `Update` 後に `Stopped` または `Completed` を探し、全て使用中のときだけ最古を選びます。

## チャレンジ：一時停止した BGM を奪わないようにする

<!-- docs:hint -->

再生中ではない Voice が全て空きとは限りません。

<!-- docs:answer -->

BGM はこのプールに入れず、効果音だけでプールを作ります。`Paused` を空きと見なさないことも大切です。

<!-- docs:end -->

次へ：[クロスフェード](crossfade.md) ／ [オーディオの入口](first.md) ／ [音源の C#](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/LessonSounds.cs)
