# ゲーム連携：ポーズ中も決定音を鳴らす

ポーズ中もメニューの決定音は鳴らしたいので、出力全体を止めずに BGM だけを一時停止します。再開時に、もともと止まっていた曲を勝手に鳴らさないようにします。

## Playground

「BGM を再生」→「メニューを開く」→「決定音」→「ゲームに戻る」を試します。次はリセットして、BGM を再生せずに開いて戻ってください。

<!-- lumyte:example id=game kind=signals -->
```csharp
using Lumyte.Audio.Abstractions;

float[] song = LessonSounds.Melody();
float[] effect = LessonSounds.Coin();
bool menu = false;
bool resume = false;
bool ShouldResume(AudioPlaybackState state) => state == AudioPlaybackState.Playing;
var audio = preview.Audio;
audio.Connect(device =>
{
    var theme = audio.Keep(device.CreateClip(new(48000, 1), song));
    var coin = audio.Keep(device.CreateClip(new(48000, 1), effect));
    var bgm = audio.Track("BGM", theme, device.CreateVoice(theme, AudioBus.Music));
    var se = audio.Track("コイン", coin, device.CreateVoice(coin, AudioBus.Effects));
    bgm.Loop = true;
    audio.PlayButton("BGM を再生", () => { if (!menu) bgm.Play(); });
    preview.Button("メニューを開く", () =>
    {
        if (menu) return;
        device.Update();
        resume = ShouldResume(bgm.State);
        if (resume) bgm.Pause();
        menu = true;
    });
    audio.PlayButton("決定音", () => { if (menu) se.Play(); });
    audio.PlayButton("ゲームに戻る", () =>
    {
        if (menu && resume) bgm.Play();
        menu = resume = false;
    });
    preview.Button("両方止める", () => { bgm.Stop(); se.Stop(); resume = false; });
    preview.Text("画面", () => menu ? "メニュー" : "ゲーム");
    preview.Text("戻ると再生", () => resume ? "はい" : "いいえ");
});
```

<!-- lumyte:verify -->
```csharp
if (menu || resume || !ShouldResume(AudioPlaybackState.Playing) || ShouldResume(AudioPlaybackState.Paused) || ShouldResume(AudioPlaybackState.Stopped)) throw new InvalidOperationException("Menu policy");
```

## ポーズで止まるものを決める

[ゲーム更新の停止](../../game/worlds.md) だけでは、別の時計で進む音は止まりません。[入力の切り替え](../../input/menu.md) でメニューを開いた瞬間に一度だけ再生状態を保存します。`menu` のガードがないと、二重に開いたときに `Paused` を上書きして再開できなくなります。

[UI のゲームメニュー](../../ui/tutorial/game.md) に組み込むときも、描画のたびではなく画面遷移の処理から呼び出します。

## チャレンジ：メニュー中に曲を止めたらどうなる？

<!-- docs:hint -->

停止処理は `resume` も更新しています。

<!-- docs:answer -->

「両方止める」→「ゲームに戻る」では無音のままです。停止した曲の先頭から勝手に再生しないためです。

<!-- docs:end -->

次へ：[共有リソースと寿命](../resources.md) ／ [オーディオの入口](first.md) ／ [音源の C#](../../../../samples/Lumyte.Documentation.Runner/Host/Shared/LessonSounds.cs)
