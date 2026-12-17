# 動きの終わりと合図を区別する（OccurredAt・ObservedAt）

1 秒のアニメーションの途中で着地音の合図を出し、終わったら待機に戻します。1 回の更新で両方を受け取ったとき、合図の発生元と、画面に反映する値は別の状態に属します。

## 1 ステップずつ試す

「1 秒進める」で、合図が「空中」、出力が「待機」の値 0 であることを確認してください。次にリセットして「0.75 秒進める」→「0.25 秒進める」と分け、どの更新に合図が届くかを比べます。

<!-- lumyte:example id=state-events kind=signals -->
```csharp
using Lumyte.Animation;
using Lumyte.Core.Time;
using static Lumyte.Animation.ComposeAnimation;

var clock = new ManualClock();
var origin = clock.Now;
var weight = AnimationChannel<float>.Create();
var second = Duration.FromSeconds(1);
var contact = Duration.FromSeconds(0.75);
var air = new Tween<float>(1, 1, second, AnimationInterpolators.Float, AnimationEasing.Linear);
var idle = new Tween<float>(0, 0, second, AnimationInterpolators.Float, AnimationEasing.Linear);
var machine = StateMachine<string, bool>("空中")[
    State<string, bool>("空中", Timeline()[
        Track<float>(weight, air), Sequence()[Delay(contact), Marker("着地")]])[
        Transition<string, bool>("待機", onCompleted: true)],
    State<string, bool>("待機", Timeline()[Track<float>(weight, idle)], wrap: AnimationWrapMode.Loop)
].Build(clock, true);
var output = new AnimationOutput();
var events = new List<AnimationStateEvent<string>>();
var changes = new List<AnimationStateTransition<string>>();
void Read(double seconds)
{
    clock.Advance(Duration.FromSeconds(seconds));
    output.Clear();
    events.Clear();
    changes.Clear();
    machine.Update(true, output, events, changes);
}
Read(0);

preview.Text("状態", () => machine.CurrentState);
preview.Text("空中の重み", () => output.TryGet(weight, out float v) ? v.ToString("F0") : "なし");
preview.Text("今回の合図", () => events.Count == 0 ? "なし" :
    $"{events[0].State}・{events[0].Occurrence.Event.Name} {(events[0].OccurredAt - origin).TotalSeconds:F2} 秒");
preview.Text("今回の遷移", () => changes.Count == 0 ? "なし" :
    $"{changes[0].To} {(changes[0].ObservedAt - origin).TotalSeconds:F2} 秒");
preview.Button("1 秒進める", () => Read(1));
preview.Button("0.75 秒進める", () => Read(0.75));
preview.Button("0.25 秒進める", () => Read(0.25));
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("1 秒進める");
if (events.Count != 1 || changes.Count != 1 || events[0].State != "空中" || machine.CurrentState != "待機"
    || changes[0].ObservedAt - events[0].OccurredAt != Duration.FromSeconds(0.25)
    || !output.TryGet(weight, out float v) || v != 0)
    throw new InvalidOperationException("Expected outgoing marker and incoming value.");
```

## 同じフレームに届く 3 種類の結果

1. `AnimationStateEvent.State` は合図を出した状態です。`OccurredAt` はその合図が起きた時計上の時点です。最初の状態の「着地」は開始から 0.75 秒です。
2. `AnimationStateTransition.From` と `To` は今回の遷移です。`ObservedAt` は更新で遷移を観測した時点です。1 秒まとめて進めると、着地との差は 0.25 秒です。
3. `AnimationOutput` は遷移した場合、入った先の値を返します。空中では 1、待機では 0 を出すため、この違いを判別できます。

## 受け取る側の注意

合図の所属を `machine.CurrentState` で判断すると、待機中に着地したことになってしまいます。効果音はイベントの `State` と `Occurrence` から選び、表示は出力から更新します。`Update` が `false` でも、0.75 秒のように合図だけが届く更新があります。

発生と観測はどちらも `TimePoint` です。開始時の `clock.Now` を引いて秒数を表示しています。ローカルな再生位置や PC の現在日時とは区別します。

関連：[マーカーの時刻を読む](markers.md) ／ [状態遷移の条件を選ぶ](transitions.md)
