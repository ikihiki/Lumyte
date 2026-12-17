# Animation

## 時刻を進めて透明度を読む

「0.25秒進める」を押すと、透明度が0から1まで4段階で変わります。
実時間を待たず、`ManualClock` を進めた分だけ計算します。

<!-- lumyte:example id=fade kind=signals -->
```csharp
using Lumyte.Animation;
using Lumyte.Core.Time;
using static Lumyte.Animation.ComposeAnimation;

var clock = new ManualClock();
var opacity = AnimationChannel<float>.Create();
var fade = new Tween<float>(0, 1, Duration.FromSeconds(1),
    AnimationInterpolators.Float, AnimationEasing.Linear);
var playback = new AnimationPlayback(clock, Timeline()[Track<float>(opacity, fade)].Build());
var output = new AnimationOutput();
float value = 0;
playback.Play();

preview.Text("透明度", () => value);
preview.Button("0.25秒進める", () =>
{
    if (playback.State == AnimationPlaybackState.Completed) return;
    clock.Advance(Duration.FromSeconds(0.25));
    output.Clear();
    playback.Update(output, []);
    output.TryGet(opacity, out value);
});
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("0.25秒進める");
if (value != 0.25f)
{
    throw new InvalidOperationException("Unexpected preview state.");
}
```

`Tween` が始点・終点・所要時間を決め、`Track` が結果を読むチャンネルを指定します。
1秒で完了します。最初から試すには「リセット」を押します。

次へ：[3 種類の動きを見比べる](easing.md) ／ [再生・一時停止・シーク](player.md) ／ [終了時に待機へ戻す](state-machine.md) ／ [経過時間でプレイヤーを動かす](../game/movement.md)

## 手元での実行と検証

ManualClockで時刻を進め、Timelineの値とイベントを取得します。実時間の待機やGPUは不要です。

## 実行環境と操作

Uses the existing Lumyte.Composition factories to construct a forward/reverse fade repeated twice. A ManualClock drives playback, and the consumer retrieves values and events after evaluation. No UI, bone structures, state machine or target callbacks are owned by the animation library.

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -- --id features/animation/README.md#timeline
```

The final update reports completion at 4 seconds. The `Cycle` marker is collected at 2 and 4 seconds.

The second example composes a segment with temporal and spatial Bezier curves,
reversed source time and a half-weight blend. `SourceTrack` builds every nested
source as part of the single `Timeline.Build()`. Its midpoint reports `25.0`.
No file loader or value application is required to evaluate these sources.

## 実行コード

<!-- lumyte:example id=timeline -->
```csharp
using Lumyte.Animation;
using Lumyte.Core.Time;
using static Lumyte.Animation.ComposeAnimation;

var opacity = AnimationChannel<float>.Create();
var fadeIn = new Tween<float>(0, 1, Duration.FromSeconds(1), AnimationInterpolators.Float, AnimationEasing.Linear);
ComposeAnimation.Definitions.Timeline forward = Timeline()[Track<float>(opacity, fadeIn)];
AnimationTimeline timeline = Timeline()[Repeat(2)[Sequence()[forward, Reverse()[forward], Marker("Cycle")]]].Build();
var clock = new ManualClock();
var playback = new AnimationPlayback(clock, timeline);
var output = new AnimationOutput();
var events = new List<AnimationEventOccurrence>();
playback.Play();

for (int frame = 0; frame < 8; frame++)
{
    clock.Advance(Duration.FromSeconds(0.5));
    output.Clear();
    events.Clear();
    bool completed = playback.Update(output, events);
    if (!output.TryGet(opacity, out float value))
    {
        throw new InvalidOperationException("The opacity channel did not produce a value.");
    }

    Console.WriteLine($"{playback.Position.TotalSeconds:F1}s opacity={value:F1} events={events.Count} completed={completed}");
}

if (playback.State != AnimationPlaybackState.Completed)
{
    throw new InvalidOperationException("The finite repeated timeline did not complete.");
}

var duration = Duration.FromSeconds(2);
var position = AnimationChannel<float>.Create();
ComposeAnimation.Definitions.Curve<float> motion = Curve<float>(duration, AnimationInterpolators.Float)[
    new AnimationKey<float>(Duration.Zero, 0)
    {
        Timing = AnimationTimings.CubicBezier(0.42, 0, 0.58, 1),
        Interpolator = AnimationInterpolators.CubicBezier(20f, 80f, AnimationInterpolators.Float),
    },
    new AnimationKey<float>(duration, 100)];
ComposeAnimation.Definitions.Curve<Duration> reverseTime = Curve<Duration>(duration, AnimationInterpolators.Duration)[
    new AnimationKey<Duration>(Duration.Zero, duration),
    new AnimationKey<Duration>(duration, Duration.Zero)];
ComposeAnimation.Definitions.Blend<float> blended = Blend<float>(
    from: TimeRemap<float>(value: motion, timeMap: reverseTime),
    to: Sampled<float>(new Tween<float>(0, 0, duration, AnimationInterpolators.Float, AnimationEasing.Linear)),
    weight: Sampled<float>(new Tween<float>(0.5f, 0.5f, duration, AnimationInterpolators.Float, AnimationEasing.Linear)),
    interpolator: AnimationInterpolators.Float);
AnimationTimeline composed = Timeline()[SourceTrack<float>(position, blended)].Build();
var composedClock = new ManualClock();
var composedPlayback = new AnimationPlayback(composedClock, composed);
composedPlayback.Play();
composedClock.Advance(Duration.FromSeconds(1));
output.Clear();
events.Clear();
composedPlayback.Update(output, events);
if (!output.TryGet(position, out float composedValue) || MathF.Abs(composedValue - 25) > 0.0001f)
{
    throw new InvalidOperationException("The composed easing, spatial curve, time map and blend did not produce 25.");
}

Console.WriteLine($"composed midpoint={composedValue:F1}");
```

コード内の期待結果が成立しなければ実行は失敗します。
