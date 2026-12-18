# アニメーションのしくみ：時刻から値を作る

コインを拾って得点欄へ飛ばすとき、必要なのは「今どこに、どの大きさで描くか」です。`Lumyte.Animation` が計算するのは位置や半径の **値** です。コインを描くのは描画側、取得を記録するのはゲーム側です。同じ時間の仕組みを UI の透明度やカメラの向きにも使えます。

まず [動きの違いを見比べる](easing.md) か、下のフェードで時計を進めてみてください。値を読む例は WebGPU がなくても動きます。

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

0.25 秒なら 0.25、0.5 秒なら 0.5 です。4 段階しかないのではなく、ボタン 1 回に 0.25 秒ずつ進めているだけです。「リセット」で最初から試せます。

## 元の値から画面まで

1. **時刻から値へ。** `Tween<float>` は始点・終点・所要時間と補間方法を持つ `IAnimationSource<float>` です。時刻を直接指定できるなら `fade.Sample(Duration.FromSeconds(0.5))` だけで 0.5 を得られます。途中で値を指定したいときは [キーフレーム](keyframes.md) を使います。
2. **いつ、どこへ出すか。** `Track` は値のソースを [チャンネル](channels.md) に結びます。`Timeline()[…].Build()` で開始時刻と長さを決めます。複数の動きを [並べる](sequence.md) ときも共通の時間軸を使えます。
3. **再生を進める。** `AnimationPlayback` が時計を読み、`Update` で現在の値と、前回から通過した [合図](markers.md) を返します。`ManualClock` は自分で進めるので、テストやコマ送りに向きます。実時間で進める場合は `SystemMonotonicClock` を渡します。
4. **値を使う。** `output.TryGet` で結果を取り出し、透明度、位置、回転などに適用します。[コインの例](player.md) は位置と半径を同時に読み、[2D 描画](../graphics/drawing2d/shapes.md) に渡します。

固定のタイムラインは最初に組み立て、更新では時計を進めて値を読みます。毎回プレイヤーを作り直すと、状態も時刻も先頭に戻ってしまいます。

## 作りたい動きから選ぶ

- **動きの質を変える**：[時間ベジェ](timing.md) は進み方、[空間ベジェ](path.md) は道筋、[Hermite](hermite.md) は出発・到着時の速度、[Quaternion](rotation.md) は向きを扱います。[コマの切り替え](hold.md) ではあえて補間しません。
- **複数の動きを合わせる**：[時間差](stagger.md) ／ [往復](reverse.md) ／ [早送りと静止](remap.md) ／ [重み付きブレンド](blend.md)
- **再生を制御する**：[一時停止と中断](controls.md) ／ [終端の値を残すか](fill.md) ／ [完了とループ](loop.md)
- **ゲームと連携する**：[完了で待機へ戻す](state-machine.md) ／ [入力の優先順位](transitions.md) ／ [合図と遷移の時刻](state-events.md) ／ [プレイヤーを操作する](../game/movement.md)

## 動く見本の読み方

「実行」で C# が起動し、ボタンが「リセット」に変わります。動かすには見本の「再生」を押してください。「停止」は見本自体を閉じます。

タッチ端末や WebGPU を初期化できない環境では、アニメーションの描画例に「C# / SVG」と表示されます。再生位置や補間、操作の計算は同じ C# が担当し、記録された図形の表示だけを切り替えます。数値の例にはどちらの描画方式も必要ありません。

どのプレイヤーも 0 秒で停止した状態から始まります。動きを比べるときは、スライダーを各ページで指定した時刻に合わせてからスイッチを切り替えます。「先頭」は時刻だけを 0 秒に戻します。「リセット」は 0 秒に戻し、再生速度や比較設定も初期値に戻します。

C# の `Sample` が時刻と比較条件から表示用の値を返し、`Draw` がその値を描きます。[MotionPreview](../../../samples/Lumyte.Documentation.Runner/Host/Shared/MotionPreview.cs) は教材用に時計・操作・描画をつなぐヘルパーで、エンジンを利用するための必須 API ではありません。タブを切り替えて戻ったときに見本が急に飛ばないよう、プレイヤーでは 1 回に受け取る経過時間を最大 0.05 秒に制限しています。アプリで使うときは、必要な値の計算と [再生の更新](player.md) を取り出してください。

## 手元での実行と検証

ManualClockで時刻を進め、Timelineの値とイベントを取得します。実時間の待機やGPUは不要です。

## 実行環境と操作

1 秒のフェードとその逆再生を 2 回繰り返します。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -- --id features/animation/README.md#timeline
```

2 秒と 4 秒で `Cycle` を受け取り、4 秒で完了します。後半では時間と空間のベジェ曲線に時刻の反転と重み 0.5 のブレンドを組み合わせます。`SourceTrack` を使って定義をまとめて組み立てると、中点の結果は 25 です。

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
