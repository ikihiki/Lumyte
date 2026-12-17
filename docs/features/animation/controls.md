# 止め方を選ぶ（Pause・Stop・Cancel）

メニューを開くときは続きから再生したい。演出を中断するときはもう値を適用したくない。止め方を変えると、再生位置だけでなく出力も変わります。

## 1 ステップずつ試す

「0.5 秒進める」→「一時停止」→「0.5 秒進める」で 25 が残ることを確認します。「再生」→「2 倍速」→「0.5 秒進める」で 75 になります。そこで「中断」と「停止」を順番に試してください。

<!-- lumyte:example id=controls kind=signals -->
```csharp
using Lumyte.Animation;
using Lumyte.Core.Time;
using static Lumyte.Animation.ComposeAnimation;

var clock = new ManualClock();
var x = AnimationChannel<float>.Create();
var move = new Tween<float>(0, 100, Duration.FromSeconds(2), AnimationInterpolators.Float, AnimationEasing.Linear);
var player = new AnimationPlayback(clock, Timeline()[Track<float>(x, move)].Build());
var output = new AnimationOutput();

void Read()
{
    output.Clear();
    player.Update(output, []);
}
player.Play();
Read();

preview.Text("状態", () => player.State.ToString());
preview.Text("再生位置", () => player.Position.TotalSeconds);
preview.Text("出力", () => output.TryGet(x, out float v) ? v.ToString("F0") : "なし");
preview.Text("速度", () => player.Speed);
preview.Button("0.5 秒進める", () => { clock.Advance(Duration.FromSeconds(0.5)); Read(); });
preview.Button("一時停止", () => { player.Pause(); Read(); });
preview.Button("再生", () => { player.Play(); Read(); });
preview.Button("2 倍速", () => { player.Speed = 2; Read(); });
preview.Button("中断", () => { player.Cancel(); Read(); });
preview.Button("停止", () => { player.Stop(); Read(); });
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("0.5 秒進める");
preview.Invoke("一時停止");
preview.Invoke("0.5 秒進める");
if (!output.TryGet(x, out float value) || value != 25 || player.State != AnimationPlaybackState.Paused)
    throw new InvalidOperationException("Paused value lost.");
preview.Invoke("再生");
preview.Invoke("2 倍速");
preview.Invoke("0.5 秒進める");
if (!output.TryGet(x, out value) || value != 75)
    throw new InvalidOperationException("Unexpected playback speed.");
preview.Invoke("中断");
if (output.TryGet(x, out _) || player.Position != Duration.FromSeconds(1.5))
    throw new InvalidOperationException("Cancel should keep position only.");
preview.Invoke("停止");
if (player.Position != Duration.Zero)
    throw new InvalidOperationException("Stop should rewind.");
```

## 中断した後に再生すると？

- `Pause`：位置を保ち、`Update` でその位置の値を取り出せます。`Resume` または `Play` で続きから再生します。
- `Cancel`：中断した位置を確認できますが、`Update` は値を出しません。`Play` は先頭から始めます。
- `Stop`：位置も先頭へ戻します。出力はありません。`Resume` は一時停止のときしか効かないので、再開には `Play` を使います。

受け取り側で毎回 `output.Clear()` するのが大切です。中断前の値が残っていると、新しい出力と区別できません。

## 再生位置を進めるもの

`Speed` は有限の 0 以上の倍率です。倍率を変えた時刻から新しい速度が効きます。0 倍なら時間が進まなくても状態は `Playing` のままです。停止や逆再生を表す値として使いません。`Stop` は速度を初期化しないため、見本全体の初期化には「リセット」を使ってください。

次へ：[完了を判定する](loop.md) ／ [往復させる](reverse.md) ／ [絵を見ながら操作する](player.md)
