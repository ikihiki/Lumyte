# 往復と反復を組む（Reverse・Repeat）

左右に動く足場を作ります。1 秒の片道を繰り返すと、右端から左端に飛んでしまいます。戻りの区間を明示して、端で動きが途切れないようにします。

## 動きを比べる

スライダーを 1.25 秒に合わせてスイッチを入れ、足場の位置を比べます。速度を 0.5 倍にして、0.9 秒から再生すると折り返しが見やすくなります。

<!-- lumyte:example id=reverse kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using static Lumyte.Animation.ComposeAnimation;

var duration = Duration.FromSeconds(4);
var x = AnimationChannel<float>.Create();
var move = new Tween<float>(40, 280, Duration.FromSeconds(1),
    AnimationInterpolators.Float, AnimationEasing.Linear);
var leg = Track<float>(x, move);
var restart = Paused(Timeline()[Repeat(4)[leg]].Build());
var shuttle = Paused(Timeline()[Repeat(2)[Sequence()[leg, Reverse()[leg]]]].Build());
var output = new AnimationOutput();

AnimationPlayback Paused(AnimationTimeline clip)
{
    var player = new AnimationPlayback(new ManualClock(), clip);
    player.Play();
    player.Pause();
    return player;
}

Vector2 Sample(Duration time, bool roundTrip)
{
    var player = roundTrip ? shuttle : restart;
    player.Seek(time);
    output.Clear();
    player.Update(output, []);
    if (!output.TryGet(x, out float position))
        throw new InvalidOperationException("Missing platform position.");
    return new(position, 0);
}

void Draw(Canvas2D canvas, Vector2 value)
{
    canvas.FillRect(new Rect2D(40, 102, 240, 4), SRgba<float>.White);
    foreach (int x in new[] { 40, 280 })
        canvas.FillRoundedRect(new Rect2D(x - 5, 85, 10, 62), 4, SRgba<float>.SkyBlue);
    canvas.FillRoundedRect(new Rect2D(value.X - 34, 94, 68, 20), 8, SRgba<float>.Orange);
    canvas.FillCircle(new Vector2(value.X, 78), 16, SRgba<float>.White);
    canvas.FillCircle(new Vector2(value.X + 4, 75), 6, SRgba<float>.SkyBlue);
}

return MotionPreview.Create(duration, 0, "往復させる", Sample, Draw,
    value => $"足場の X = {value.X:F0}");
```

<!-- lumyte:verify -->
```csharp
var controls = example.Timeline ?? throw new InvalidOperationException("Missing transport.");
controls.Seek(1.25);
var before = example.Snapshot.Position;
controls.SetOption!(true);
var after = example.Snapshot.Position;
if (before.X != 100 || after.X != 220)
    throw new InvalidOperationException("Unexpected reverse comparison.");
controls.Seek(4);
if (example.Snapshot.Position.X != 40)
    throw new InvalidOperationException("Expected a complete round trip.");
controls.SetOption(false);
controls.Seek(0);
example.Click();
example.Advance(Vector2.Zero, 0.05f);
if (!example.IsPlaying || controls.Position() <= 0 || example.Record().Count == 0)
    throw new InvalidOperationException("Expected animation frames.");
controls.Seek(4);
if (example.IsPlaying || example.Record().Count == 0)
    throw new InvalidOperationException("Expected a paused final frame.");
```

## 何を 1 回と数えるか

- `Repeat(4)[leg]` は右向きの 1 秒を 4 回。1.25 秒では 2 回目の 0.25 秒で、X = 100 です。
- `Reverse()[leg]` は元の区間を終点から先頭へ読みます。`Sequence` で片道とつなぐと往復 2 秒になります。1.25 秒なら帰り始めて 0.25 秒なので、X = 220 です。
- `Repeat(2)` の子をこの往復にすると、4 秒で左端へ戻って終わります。`Repeat` と `Reverse` はそれぞれ 1 つの子を包みます。

## 終わりのある反復とループ

`Repeat` はタイムラインの構成です。決めた回数で終わるので、直後にマーカーや別の動作を置けます。再生全体を止めるまで回すなら [Loop](loop.md) を使います。

`AnimationPlayback.Speed` は負数にできません。片道の途中で止めたい、区間ごとに逆向きにしたい場合は [TimeRemap](remap.md) を使います。

関連：[1 回とループ](loop.md) ／ [再生速度と一時停止](controls.md)
