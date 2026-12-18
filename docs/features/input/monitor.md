# 入力モニター：押した操作を追う

どのキーを押したかと、ゲームが何をしたかは別の情報です。WASD の移動方向と、ジャンプやダッシュの状態を並べます。

## Playground

「実行」のあと、**D** を押したまま **J** を押します。右へ移動中のままジャンプが 1 回増えます。次は **K** でダッシュ、**South** でゲームパッドからのジャンプを試してください。画面のキーは同時に押せます。外付けキーボードなら操作欄を選んでから入力します。

<!-- lumyte:example id=monitor kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

var pad = preview.Input;
var profile = new ActionProfile([
    new("x", ActionValueKind.Axis1D), new("y", ActionValueKind.Axis1D),
    new("jump", ActionValueKind.Button), new("dash", ActionValueKind.Button)
], [
    new("left", "x", "game", InputControl.ForKey(Key.A), -Vector2.UnitX),
    new("right", "x", "game", InputControl.ForKey(Key.D), Vector2.UnitX),
    new("up", "y", "game", InputControl.ForKey(Key.W), -Vector2.UnitX),
    new("down", "y", "game", InputControl.ForKey(Key.S), Vector2.UnitX),
    new("key", "jump", "game", InputControl.ForKey(Key.J), Vector2.One),
    new("pad", "jump", "game", InputControl.ForControllerButton(ControllerButton.South), Vector2.One),
    new("run", "dash", "game", InputControl.ForKey(Key.K), Vector2.One)
], [new("game")], []);
var actions = pad.Connect("W A S D J K South Gamepad", profile);
int jumps = 0;
actions.Changed += e =>
{
    if (e.ActionId == "jump" && e.Phase == ActionPhase.Started) jumps++;
};
float Value(string id) => actions.GetState("game", id).Value.X;
preview.Text("移動 (X, Y)", () => $"{Value("x")}, {Value("y")}");
preview.Text("jump", () => Value("jump"));
preview.Text("dash", () => Value("dash"));
preview.Text("ジャンプ回数", () => jumps);
preview.Button("両方を重ねる", () =>
{
    pad.Send("J", 1);
    pad.Tap("South");
    pad.Send("J", 0);
});
```

<!-- lumyte:verify -->
```csharp
pad.Send("D", 1);
pad.Tap("J");
pad.Tap("K");
if (Value("x") != 1 || Value("dash") != 0 || jumps != 1) throw new InvalidOperationException("Independent actions");
pad.Send("D");
pad.Tap("South");
preview.Invoke("両方を重ねる");
if (jumps != 3 || actions.GetState("jump").Value.X != 0) throw new InvalidOperationException("One jump per activation");
```

## 履歴を下から読む

1. `J ↓` はデバイスが押されたという記録です。
2. `game/jump · Started` は操作の開始です。`GetState` の X が 1 になります。
3. `J ↑` はキーを離した記録です。ほかに押している入力がなければ `Canceled` で X が 0 に戻ります。

`pad.Connect` は教材の補助関数です。`ActionSystem` を作って `game` を有効化し、入力を `Advance` に渡します。実際のアプリでの接続は[入力の流れ](records.md)を参照してください。履歴はこの見本が受け取った直近 12 行のみで、上が最新です。右を X の正、下を Y の正とします。値を画面上の移動量に変えるには[方向入力](movement.md)を参照してください。

## チャレンジ：2 個のボタンで何回跳ぶ？

<!-- docs:hint -->

片方を押したまま別のボタンを押すとき、操作は一度でも 0 になるでしょうか。

<!-- docs:answer -->

「両方を重ねる」で増えるのは 1 回です。デバイスごとに加点せず、`jump` が開始したときだけ数えています。

<!-- docs:end -->

次へ：[入力記録と更新](records.md) ／ [入力の目次](README.md)
