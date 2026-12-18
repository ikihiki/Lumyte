# 再生が終わったら待機へ戻す（AnimationStateMachine）

[1 回きりの再生](loop.md) とループを組み合わせます。待機は繰り返し、操作したときだけ別の動きを 1 回再生します。「今どれを再生するか」を管理するのが `AnimationStateMachine` です。

## 再生し終えたら待機に戻る

「開始」で待機から再生へ移ります。「1秒進める」を押すと、最後まで再生し、自動で待機に戻ります。

<!-- lumyte:example id=once kind=signals -->
```csharp
using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.StateMachines;
using static Lumyte.Animation.ComposeAnimation;

var clock = new ManualClock();
var start = StateMachineTrigger.Create();
var channel = AnimationChannel<float>.Create();
var fade = new Tween<float>(0, 1, Duration.FromSeconds(1),
    AnimationInterpolators.Float, AnimationEasing.Linear);
var clip = Timeline()[Track<float>(channel, fade)];
var machine = StateMachine<string, bool>("待機")[
    State<string, bool>("待機", clip, wrap: AnimationWrapMode.Loop)[
        Transition<string, bool>("再生", trigger: start)],
    State<string, bool>("再生", clip)[Transition<string, bool>("待機", onCompleted: true)]
].Build(clock, true);

void Update() => machine.Update(true, new AnimationOutput(), [], []);
preview.Text("状態", () => machine.CurrentState);
preview.Button("開始", () => { machine.SetTrigger(start); Update(); });
preview.Button("1秒進める", () => { clock.Advance(Duration.FromSeconds(1)); Update(); });
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("開始");
preview.Invoke("1秒進める");
if (machine.CurrentState != "待機")
{
    throw new InvalidOperationException("Unexpected preview state.");
}
```

## 再生を切り替える条件を分ける

- `StateMachine<string, bool>("待機")` の最初の型は状態名、次の型は判定に渡す値です。ここでは入力に応じた条件が不要なので常に `true` を渡します。
- `Build(clock, true)` で初期状態に入り、再生も始まります。待機側は `Loop` なので、放っておいても完了で別の状態には移りません。
- 「開始」で `SetTrigger` したあと、`Update` で「待機 → 再生」が決まります。再生側に同じトリガーの遷移がないため、もう一度押しても先頭へ戻りません。
- 再生側は既定の `Once` です。終わった更新で `onCompleted: true` が成立して待機へ入ります。再生側を `Loop` にするとこの条件は成立しません。

## 再生が完了したのか、状態が変わったのか

`AnimationPlayback.Update` の戻り値は今回の完了、`machine.Update` は今回の遷移です。遷移がなくても値と合図は取得できます。[合図と遷移の時刻](state-events.md) で出力を確認し、[同時入力の優先順位](transitions.md) で条件を増やしてみましょう。

## ポーズ中の入力をどうするか

`machine.Pause()` は位置を保ち、停止中の `Update` では値を読めますが遷移を判定しません。メニュー操作のジャンプ要求を復帰直後に実行したくなければ、ゲーム側から送らないか、`ClearTriggers()` で保留中の要求を捨ててから `Resume()` します。押し続けている入力はトリガーと別なので、渡すコンテキストも確認してください。

ステージ終了時に現在の実行ごと捨てるなら `Stop()` を選び、次に `Start(context)` で初期状態から始めます。初回も読み込みと開始を分ける場合は、`Build(clock, context)` の代わりに `new AnimationStateMachine<string, bool>(clock, definition)` で停止中の状態機械を作ります。

関連：[一般の状態機械](../state-machines/README.md) ／ [ゲームの更新を止める範囲](../game/worlds.md)

## 手元での実行と検証

Actionのアニメーションが完了したらIdleへ戻します。ManualClockで進行を制御し、マーカーと遷移の時刻を確認します。

## 実行環境と操作

Composition の状態機械ノードに `Build(clock, context)` を呼び、内部制御とネストした Timeline の構築から初期入場・再生開始までを一度に行う。トリガーで有限 Repeat／Reverse のアクションを開始し、完了時のマーカーを収集して待機へ戻る。値の取得・適用は消費側で行う。

```sh
dotnet run --project samples/Lumyte.Documentation.Runner -- --id features/animation/state-machine.md#state-machine
```

この例ではマーカーが 0.8 秒で発生し、1 秒の Update で完了遷移を観測する。`events[0].OccurredAt` と `transitions[0].ObservedAt` の差を取得でき、配送側で内部の時計基準を推定する必要はない。

`bool transitioned = machine.Update(...)` の戻り値は、今回自己遷移を含む遷移を実行したかを表す。false でも現在状態の値やマーカーは出力されるため、適用処理をこの bool だけで省略しない。単独の `AnimationPlayback.Update` の bool は今回の Once 再生の完了を表す。

通常の Builder も開始済みの実行者を直接返す。

```csharp
var builder = new AnimationStateMachineBuilder<Motion, MotionInput>();
builder.AddState(Motion.Idle, Timeline()[Track<float>(amount, idle)], AnimationWrapMode.Loop);
var machine = builder.Build(clock, Motion.Idle, new MotionInput(Enabled: true));
```

構築だけを先に行う場合は `new AnimationStateMachine<Motion, MotionInput>(clock, definition)` を使用し、必要な時点で `Start(context)` を呼ぶ。子タイムラインを個別に Build する必要はない。詳しい契約と使用例は [ADR-ANIMATION-0003](../../adr/animation/ANIMATION-0003-animation-execution-and-event-time.md) を参照。

## 実行コード

<!-- lumyte:example id=state-machine -->
```csharp
using Lumyte.Animation;
using Lumyte.Animation.StateMachine.Sample;
using Lumyte.Core.Time;
using Lumyte.StateMachines;
using static Lumyte.Animation.ComposeAnimation;

var amount = AnimationChannel<float>.Create();
var action = StateMachineTrigger.Create();
var idle = new Tween<float>(0, 0, Duration.FromSeconds(1), AnimationInterpolators.Float, AnimationEasing.Linear);
var pulse = new Tween<float>(0, 1, Duration.FromSeconds(0.2), AnimationInterpolators.Float, AnimationEasing.Linear);
ComposeAnimation.Definitions.Timeline forward = Timeline()[Track<float>(amount, pulse)];
ComposeAnimation.Definitions.Timeline actionTimeline = Timeline()[
    Sequence()[
        Repeat(2)[Sequence()[forward, Reverse()[forward]]],
        Marker("Finished")]];
ComposeAnimation.Definitions.StateMachine<Motion, MotionInput> definition =
    StateMachine<Motion, MotionInput>(Motion.Idle)[
        State<Motion, MotionInput>(Motion.Idle, Timeline()[Track<float>(amount, idle)], wrap: AnimationWrapMode.Loop)[Transition<Motion, MotionInput>(Motion.Action, trigger: action)],
        State<Motion, MotionInput>(Motion.Action, actionTimeline)[Transition<Motion, MotionInput>(Motion.Idle, onCompleted: true)]];
var clock = new ManualClock();
AnimationStateMachine<Motion, MotionInput> machine = definition.Build(clock, new MotionInput(Enabled: true));
var output = new AnimationOutput();
var events = new List<AnimationStateEvent<Motion>>();
var transitions = new List<AnimationStateTransition<Motion>>();
machine.SetTrigger(action);
machine.Update(new MotionInput(Enabled: true), output, events, transitions);
Console.WriteLine($"State: {machine.CurrentState}");
output.Clear();
events.Clear();
transitions.Clear();
clock.Advance(Duration.FromSeconds(1));
bool transitioned = machine.Update(new MotionInput(Enabled: true), output, events, transitions);
if (!transitioned || machine.CurrentState != Motion.Idle || events.Count != 1 || transitions.Count != 1 || !output.TryGet(amount, out float value))
{
    throw new InvalidOperationException("The finite action must complete and return to idle.");
}

Console.WriteLine($"{transitions[0].From} -> {transitions[0].To}, value={value:F1}, marker={events[0].Occurrence.Event.Name}");
Duration completedBeforeTransition = transitions[0].ObservedAt - events[0].OccurredAt;
Console.WriteLine($"Marker preceded transition by {completedBeforeTransition.TotalSeconds:F1} seconds.");
```

## この例で使う型

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Animation.StateMachine.Sample;

internal enum Motion
{
    /// <summary>Specifies idle.</summary>
    Idle,

    /// <summary>Specifies action.</summary>
    Action,
}
```

<!-- lumyte:declarations -->
```csharp
namespace Lumyte.Animation.StateMachine.Sample;

internal readonly record struct MotionInput(bool Enabled);
```
