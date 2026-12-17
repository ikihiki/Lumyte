# 同時入力の優先順位を決める（Trigger・Condition）

移動ボタンを押したままジャンプしたら、歩行とジャンプのどちらを再生するべきでしょう。押し続ける入力と、一度だけ起こる入力を分けます。

## 1 ステップずつ試す

「移動とジャンプ」を押すと、移動中でも先にジャンプします。「1 秒進める」で待機へ、「再判定」で歩行になります。リセット後に「移動を切替」だけを押したときと比べましょう。

<!-- lumyte:example id=transitions kind=signals -->
```csharp
using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.StateMachines;
using static Lumyte.Animation.ComposeAnimation;

var clock = new ManualClock();
var jump = StateMachineTrigger.Create();
var clip = Timeline()[Delay(Duration.FromSeconds(1))].Build();
var builder = new AnimationStateMachineBuilder<string, bool>();
builder.AddState("待機", clip, AnimationWrapMode.Loop);
builder.AddState("歩行", clip, AnimationWrapMode.Loop);
builder.AddState("空中", clip);
builder.AddTransition("待機", "歩行", condition: (moving, _) => moving);
builder.AddTransition("歩行", "待機", condition: (moving, _) => !moving);
builder.AddTransition("待機", "空中", trigger: jump, priority: 10);
builder.AddTransition("歩行", "空中", trigger: jump, priority: 10);
builder.AddTransition("空中", "待機", onCompleted: true);

bool moving = false;
var machine = builder.Build(clock, "待機", moving);
string last = "―";
void Read()
{
    var changes = new List<AnimationStateTransition<string>>();
    bool changed = machine.Update(moving, new AnimationOutput(), [], changes);
    last = changed ? $"{changes[0].From} → {changes[0].To}" : "変化なし";
}
preview.Text("移動入力", () => moving ? "あり" : "なし");
preview.Text("状態", () => machine.CurrentState);
preview.Text("今回の遷移", () => last);
preview.Button("移動を切替", () => { moving = !moving; Read(); });
preview.Button("移動とジャンプ", () => { moving = true; machine.SetTrigger(jump); Read(); });
preview.Button("1 秒進める", () => { clock.Advance(Duration.FromSeconds(1)); Read(); });
preview.Button("再判定", Read);
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("移動とジャンプ");
if (machine.CurrentState != "空中")
    throw new InvalidOperationException("Expected jump priority.");
preview.Invoke("1 秒進める");
if (machine.CurrentState != "待機")
    throw new InvalidOperationException("Expected one transition per update.");
preview.Invoke("再判定");
if (machine.CurrentState != "歩行")
    throw new InvalidOperationException("Expected a persistent condition.");
preview.Invoke("移動を切替");
if (machine.CurrentState != "待機")
    throw new InvalidOperationException("Expected idle.");
```

## 続く条件と、今回だけの要求

`AnimationStateMachineBuilder<string, bool>` の型は順に状態の ID と、判定に渡すコンテキストです。ここでは判定に集中するため、各状態に長さ 1 秒の `Delay` だけを置きます。

- `condition` は更新ごとに渡す移動フラグを見ます。第 2 引数の `AnimationStateInfo` から再生位置、長さ、完了状態も読めます。
- `SetTrigger` は今回のジャンプ要求です。同じトリガーを重ねて送っても回数は蓄積されません。空中にジャンプ遷移はないので、空中で送って判定済みの要求が着地時に残ることもありません。
- `priority` の大きい遷移を優先します。待機から歩行は既定の 0、空中へは 10 です。どちらも成立するときは空中が選ばれます。

## 更新を分ける理由

1 回の `Update` で選ばれる遷移は最大 1 つです。着地で「空中 → 待機」を選んだら、その更新でさらに「待機 → 歩行」とは進みません。次の更新でも移動入力は残っているので、時刻を進めなくても「再判定」で歩行に入れます。

## チャレンジ：着地してすぐ歩く

移動中に限り、着地の更新で歩行へ直接移るには？

<!-- docs:hint -->

待機を経由せず、空中からの経路を 1 つ増やします。

<!-- docs:answer -->

既存の空中から待機への経路を残し、構築前に `builder.AddTransition("空中", "歩行", condition: (moving, _) => moving, onCompleted: true, priority: 10);` を追加します。入力がなければ従来どおり待機へ移ります。

<!-- docs:end -->

関連：[状態遷移の最初の例](state-machine.md) ／ [遷移したフレームの値を読む](state-events.md)
