# イージング：同じ 2 秒の動きを比べる

上から等速（Linear）、ゆっくり出発（EaseIn）、ゆっくり停止（EaseOut）です。始点と終点、時間はすべて同じです。

**クリックで再生・一時停止**します。止めてポインターを左右に動かすと、その時刻の位置を確認できます。下のスライダーでも時刻を指定できます。「先頭」で 0 秒に戻し、「再生」で 3 本の動きを見比べてください。

<!-- lumyte:example id=race kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

Tween<float> Lane(AnimationEasing easing) =>
    new(24, 296, Duration.FromSeconds(2), AnimationInterpolators.Float, easing);
var linear = Lane(AnimationEasing.Linear);
var easeIn = Lane(AnimationEasing.EaseIn);
var easeOut = Lane(AnimationEasing.EaseOut);
float time = 0;
float speed = 1;
bool running = false;
int revision = 0;
float At(Tween<float> lane) => lane.Sample(Duration.FromSeconds(time));

return new DrawingExample2D(
    record: canvas =>
    {
        canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.06f, 0.1f, 0.2f, 1));
        for (int y = 42; y <= 138; y += 48)
            canvas.FillRect(new Rect2D(24, y - 1, 272, 2), new SRgba<float>(0.23f, 0.34f, 0.46f, 1));
        canvas.FillCircle(new Vector2(At(linear), 42), 10, SRgba<float>.White);
        canvas.FillCircle(new Vector2(At(easeIn), 90), 10, SRgba<float>.Orange);
        canvas.FillCircle(new Vector2(At(easeOut), 138), 10, SRgba<float>.SkyBlue);
    },
    snapshot: () => new DrawingExampleState(new Vector2(At(easeIn), At(easeOut)), SRgba<float>.White, revision),
    click: () =>
    {
        if (time >= 2) time = 0;
        running = !running;
        revision++;
    },
    pointerMove: p =>
    {
        if (!running) time = Math.Clamp((p.X - 24) / 136, 0, 2);
        revision++;
    },
    advance: (_, seconds) =>
    {
        if (!running) return;
        time = Math.Min(2, time + seconds * speed);
        running = time < 2;
        revision++;
    },
    playing: () => running,
    caption: () => $"{time:F2} s ｜ Linear {At(linear):F0} ・ In {At(easeIn):F0} ・ Out {At(easeOut):F0}",
    timeline: new DrawingTimeline(2, () => time,
        seconds => { time = (float)seconds; running = false; revision++; },
        rate => speed = (float)rate));
```

<!-- lumyte:verify -->
```csharp
example.MovePointer(new Vector2(160, 0));
if (example.Snapshot.Position.X >= 160 || example.Snapshot.Position.Y <= 160) throw new InvalidOperationException("Easing order");
example.Click();
for (int i = 0; i < 24; i++) example.Advance(Vector2.Zero, 0.05f);
if (example.IsPlaying || example.Snapshot.Position != new Vector2(296, 296)) throw new InvalidOperationException("End");
example.Click();
if (!example.IsPlaying || example.Snapshot.Position != new Vector2(24, 24)) throw new InvalidOperationException("Replay");
```

## 中間の位置を読む

1 秒で白い円はちょうど中央、オレンジはその左、水色は右です。`Tween.Sample` に渡すのは前回からの差ではなく、開始からの時刻です。範囲外を渡さないよう、終点で 2 秒に切り詰めます。

## 速さを選ぶ

時間の割合を `u` とすると、上の `Linear` は `u`、中央の `EaseIn` は `u × u`、下の `EaseOut` は `1 − (1 − u)²` だけ距離を進みます。半分の時間で進む距離は順に 50%、25%、75% です。時間も距離も変えずに、加速や減速を表現できます。

もう 1 つの組み込みの `EaseInOut` は前半に加速し後半に減速します。中央の列の `EaseIn` をこれに置き換えると、1 秒では等速と重なるので、0.5 秒と 1.5 秒で比べます。出発・到着の両方を柔らかくしたいときに使います。

もっと細かく調整するなら [時間ベジェ](timing.md)、途中の位置を指定するなら [キーフレーム](keyframes.md) を使います。動きの道筋自体を曲げるときは [空間ベジェ](path.md) です。

[移動と拡大を同期するプレイヤー](player.md)では、2 本のトラックを `AnimationPlayback` で制御します。値だけを確認するなら[時計を手で進める](README.md)、終了時に別の動きへ切り替えるなら[状態遷移](state-machine.md)に進んでください。
