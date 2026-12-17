# 1 回だけ再生する・ループする（Once・Loop）

1 秒で終わる演出と、何度も繰り返す待機モーションを同じ時計で再生します。完了した瞬間に 1 回だけ次の処理を呼びたいときに、どこを見ればよいかを確かめます。

## 1 ステップずつ試す

「0.5 秒進める」を 3 回押します。2 回目と 3 回目の Once の状態は同じですが、「今回完了」は異なります。Loop の位置にも注目してください。

<!-- lumyte:example id=loop kind=signals -->
```csharp
using Lumyte.Animation;
using Lumyte.Core.Time;
using static Lumyte.Animation.ComposeAnimation;

var clock = new ManualClock();
var clip = Timeline()[Delay(Duration.FromSeconds(1))].Build();
var once = new AnimationPlayback(clock, clip, AnimationWrapMode.Once);
var loop = new AnimationPlayback(clock, clip, AnimationWrapMode.Loop);
var output = new AnimationOutput();
bool finished = false;
once.Play();
loop.Play();

preview.Text("Once の位置", () => once.Position.TotalSeconds);
preview.Text("Once の状態", () => once.State.ToString());
preview.Text("今回完了", () => finished ? "はい" : "いいえ");
preview.Text("Loop の位置", () => loop.Position.TotalSeconds);
preview.Button("0.5 秒進める", () =>
{
    clock.Advance(Duration.FromSeconds(0.5));
    output.Clear();
    finished = once.Update(output, []);
    output.Clear();
    loop.Update(output, []);
});
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("0.5 秒進める");
preview.Invoke("0.5 秒進める");
if (!finished || loop.Position != Duration.Zero || once.Position != clip.Duration)
    throw new InvalidOperationException("Unexpected wrap boundary.");
preview.Invoke("0.5 秒進める");
if (finished || once.State != AnimationPlaybackState.Completed || loop.Position != Duration.FromSeconds(0.5))
    throw new InvalidOperationException("Repeated completion.");
```

## 「完了した」と「完了している」

`Delay` だけのタイムラインでも時間と完了を扱えます。`AnimationPlayback.Update` が `true` になるのは、`Once` の再生が **今回** 完了したときです。次の更新は `false` ですが、`State` は `Completed` のままです。完了音を 1 回だけ鳴らすなら前者、完了画面を表示し続けるなら後者を使います。

## 長さに達した瞬間

`Once` は終点の 1 秒で止まります。`Loop` の位置は周期内の時刻なので 1 秒ちょうどでは 0、1.5 秒なら 0.5 です。現在位置だけから何周したかは分かりません。

最後に止めたいなら [Repeat](reverse.md) で反復回数を決めてから `Once` で再生します。ループ中に毎周何かを起こしたいなら、[マーカー](markers.md) を置きます。

関連：[通過した合図](markers.md) ／ [完了で次の状態へ移る](state-machine.md)
