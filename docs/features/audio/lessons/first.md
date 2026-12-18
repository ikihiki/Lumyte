# 最初の効果音：コインを拾う

ゲームでコインに触れた瞬間だけ、短い上昇音を鳴らします。音の出口が **Device**、繰り返し使う音のデータが **Clip**、再生位置を持つ一回分の再生役が **Voice** です。

## Playground

端末の音量を下げて「実行」→「コインを拾う」の順に押してください。「実行」だけでは鳴りません。3 音が終わると、表示は「再生終了」、位置は 17,280 フレームになります。もう一度押すと先頭から鳴ります。

<!-- lumyte:example id=first kind=signals -->
```csharp
using Lumyte.Audio.Abstractions;

float[] samples = LessonSounds.Coin();
var audio = preview.Audio;
audio.Connect(device =>
{
    var clip = audio.Keep(device.CreateClip(new(48000, 1), samples));
    var voice = audio.Track("コイン", clip, device.CreateVoice(clip));
    audio.PlayButton("コインを拾う", voice.Play);
    preview.Button("止める", voice.Stop);
});
```

<!-- lumyte:verify -->
```csharp
if (samples.Length != 17280 || samples.Max() <= 0 || samples.Min() >= 0) throw new InvalidOperationException("Coin PCM");
```

## ゲーム側に移すとき

1. ロード時に `device.CreateClip` で PCM を一度コピーし、`device.CreateVoice(clip)` で再生役を用意します。
2. [取得を判定した瞬間](../../game/collection.md)に `voice.Play()`。毎フレーム呼ぶと、終了後にまた鳴ってしまいます。再生中の同じ Voice への Play は重ね鳴らしになりません。
3. 所有スレッドで `device.Update()` を呼んでから状態・位置を読みます。これは音を進める命令ではなく、観測値を更新する命令です。
4. 画面を閉じるときは Voice → Clip → Device の順に解放します。再生関数の末尾で即座に解放すると、音が途切れます。

## 見本のコードを読む

`preview`、[音声パネル](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/AudioPreview.cs)、`LessonSounds` は教材用です。`Connect` は用意済みの Device を渡し、`Keep` と `Track` は逆順の解放と表示を担当します。`PlayButton` だけが利用者の操作から `ResumeOutputAsync` を待ち、指定された処理を呼びます。数値を変えるとコード中の初期値も変わります。枠の「停止」は例全体を閉じ、タブを隠すと再生を止めます。

アプリでの準備は [Web Audio](../browser.md) または [OpenAL](../openal.md) を参照してください。WebGPU は不要です。音が聞こえない場合は [出力状態の確認](../browser.md#音が出ないとき) へ。

## チャレンジ：再生中でも先頭から鳴らす

<!-- docs:hint -->

停止すると位置はどこに戻るでしょう。

<!-- docs:answer -->

同じ Voice で `voice.Stop(); voice.Play();` と続けます。前の音を残すなら [別の Voice](overlap.md) を用意します。

<!-- docs:end -->

次へ：[Clip と Voice](clips.md) ／ [オーディオの入口](first.md) ／ [音源の C#](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/LessonSounds.cs)
