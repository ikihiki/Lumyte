# アニメーションプレイヤー：移動と拡大を同期する

[コインラン](../game/README.md)で拾ったコインを得点欄に移す動きを作ります。オレンジの円は右へ進みながら小さくなります。位置と半径は別々に計算しますが、どちらも同じ 2 秒間のタイムラインを使います。

## 再生して途中で止める

1. 「実行」→「再生」を押します。円のクリックか、描画領域にフォーカスして Space でも切り替えられます。
2. 時刻のスライダーを 1 秒に合わせます。自動的に一時停止します。中心は X = 160、半径は 14 です。半径は等速なら 20 ですが、ここでは最初に速く縮みます。
3. 0.5 倍で再開し、再生中に 2 倍へ切り替えます。速度を変えてもその場で位置は飛びません。「先頭」は時刻を 0 に戻し、カードの「リセット」は速度も初期値に戻します。

<!-- lumyte:example id=player kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using static Lumyte.Animation.ComposeAnimation;

var clock = new ManualClock();
var position = AnimationChannel<float>.Create();
var size = AnimationChannel<float>.Create();
var duration = Duration.FromSeconds(2);
var travel = new Tween<float>(40, 280, duration, AnimationInterpolators.Float, AnimationEasing.Linear);
var shrink = new Tween<float>(32, 8, duration, AnimationInterpolators.Float, AnimationEasing.EaseOut);
var timeline = Timeline()[Track<float>(position, travel), Track<float>(size, shrink)].Build();
var playback = new AnimationPlayback(clock, timeline);
var output = new AnimationOutput();
var events = new List<AnimationEventOccurrence>();
float x = 40;
float radius = 32;
int revision = 0;

void Sample()
{
    output.Clear();
    events.Clear();
    playback.Update(output, events);
    output.TryGet(position, out x);
    output.TryGet(size, out radius);
    revision++;
}

void Seek(double seconds)
{
    if (playback.State == AnimationPlaybackState.Completed) playback.Play();
    playback.Pause();
    playback.Seek(Duration.FromSeconds(seconds));
    Sample();
}

void Toggle()
{
    if (playback.State == AnimationPlaybackState.Playing)
    {
        playback.Pause();
    }
    else
    {
        if (playback.Position == duration) Seek(0);
        playback.Play();
    }

    Sample();
}

playback.Play();
Seek(0);
return new DrawingExample2D(
    record: canvas =>
    {
        canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
        canvas.FillRect(new Rect2D(40, 89, 240, 2), SRgba<float>.SkyBlue);
        for (int i = 0; i <= 4; i++)
            canvas.FillCircle(new Vector2(40 + i * 60, 90), 4, SRgba<float>.White);
        canvas.FillCircle(new Vector2(x, 90), radius, SRgba<float>.Orange);
        canvas.FillRect(new Rect2D(x - 1, 90 - radius / 2, 2, radius), SRgba<float>.White);
    },
    snapshot: () => new DrawingExampleState(new Vector2(x, radius), SRgba<float>.Orange, revision),
    click: Toggle,
    advance: (_, seconds) =>
    {
        if (playback.State != AnimationPlaybackState.Playing) return;
        clock.Advance(Duration.FromSeconds(seconds));
        Sample();
    },
    playing: () => playback.State == AnimationPlaybackState.Playing,
    caption: () => $"X = {x:F0} ・ 半径 {radius:F1}",
    timeline: new DrawingTimeline(duration.TotalSeconds, () => playback.Position.TotalSeconds,
        Seek, rate => playback.Speed = rate));
```

<!-- lumyte:verify -->
```csharp
var track = example.Timeline ?? throw new InvalidOperationException("Timeline");
track.Seek(1);
if (example.IsPlaying || example.Snapshot.Position != new Vector2(160, 14)) throw new InvalidOperationException("Midpoint");
example.Advance(Vector2.Zero, 0.05f);
if (track.Position() != 1) throw new InvalidOperationException("Pause");
track.SetSpeed(2);
example.Click();
for (int i = 0; i < 11; i++) example.Advance(Vector2.Zero, 0.05f);
if (example.IsPlaying || example.Snapshot.Position != new Vector2(280, 8)) throw new InvalidOperationException("Completion");
track.Seek(0.5);
if (example.IsPlaying || example.Snapshot.Position.X != 100 || example.Record().Count != 9) throw new InvalidOperationException("Seek after completion");
```

## 時刻を決める処理と描画を分ける

- `Timeline` 直下の 2 本の `Track` は同時に始まります。順番に実行する `Sequence` にすると全体が 4 秒に伸びます。
- `ManualClock` にはフレーム間の経過時間だけを渡します。再生速度は `AnimationPlayback.Speed` に任せ、時計側で二重に掛けません。
- `Seek` しただけでは `x` と `radius` は変わりません。`Update` で指定時刻の値を取り出し、`record` ではその結果だけを描きます。再描画の回数は再生時間に影響しません。

`DrawingTimeline` は教材の操作欄と C# をつなぐ部品です。自分のアプリでは、スライダーから `Seek`、ボタンから `Toggle` を呼びます。再生完了後の `Play` は先頭に戻るので、途中から再開したいときは先に一時停止状態で位置を決めます。

## チャレンジ：移動だけ先に終える

移動を 1 秒、縮小を 2 秒で終えたい場合、再生速度を 2 倍にしてよいでしょうか。

<!-- docs:hint -->

同じ時計から値を受け取っているトラックの数を考えます。

<!-- docs:answer -->

速度を上げると両方が速くなります。`travel` の第 3 引数だけを `Duration.FromSeconds(1)` に変えます。最初の 1 秒で右端に着き、残りの 1 秒はその場で小さくなります。

<!-- docs:end -->

仕組みを分けて試す：[出力先](channels.md) ／ [止め方と再開](controls.md) ／ [直列と並列](sequence.md) ／ [ループの境界](loop.md)

[同じ時間でイージングを比べる](easing.md) ／ [完了を次の状態への合図にする](state-machine.md) ／ [ポーズ中の更新を止める](../game/worlds.md)
