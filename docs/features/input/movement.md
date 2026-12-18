# 方向入力：WASD でプレイヤーを動かす

左右と上下を別々の軸で受け取り、最後に 1 本の移動ベクトルを作ります。右と下を同時に押しても斜めだけ速くならないようにします。

## Playground

画面の D またはキーボードの D を押し続けます。S を同時に押すと右下に進みます。「斜めに 0.5 秒」で同じ操作を再現できます。

<!-- lumyte:example id=movement kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

int speed = 100;
var pad = preview.Input;
var position = new Vector2(160, 80);
var profile = new ActionProfile([
    new("x", ActionValueKind.Axis1D), new("y", ActionValueKind.Axis1D)
], [
    new("left", "x", "game", InputControl.ForKey(Key.A), -Vector2.UnitX),
    new("right", "x", "game", InputControl.ForKey(Key.D), Vector2.UnitX),
    new("up", "y", "game", InputControl.ForKey(Key.W), -Vector2.UnitX),
    new("down", "y", "game", InputControl.ForKey(Key.S), Vector2.UnitX)
], [new("game")], []);
var actions = new ActionSystem(profile);
preview.Own(actions);
actions.QueueContextActivation("game");
var last = TimeSpan.Zero;
var direction = Vector2.Zero;
pad.Listen("W A S D Player Clock", (batch, now) =>
{
    position += direction * speed * (float)(now - last).TotalSeconds;
    position = Vector2.Clamp(position, new(10), new(310, 150));
    last = now;
    actions.Advance(batch, now);
    direction = new(actions.GetState("x").Value.X, actions.GetState("y").Value.X);
    if (direction.LengthSquared() > 1) direction = Vector2.Normalize(direction);
});
pad.Slider(nameof(speed), "速度 (px/s)", speed, 40, 200, 10, n => speed = n);
preview.Button("斜めに 0.5 秒", () =>
{
    pad.Send("D", 1); pad.Send("S", 1);
    pad.Step(500);
    pad.Send("D"); pad.Send("S");
});
preview.Text("X", () => (int)position.X);
preview.Text("Y", () => (int)position.Y);
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("斜めに 0.5 秒");
if (Math.Abs(Vector2.Distance(position, new(160, 80)) - 50) > 0.01 || direction != Vector2.Zero)
    throw new InvalidOperationException("Diagonal distance");
```

## 軸を合成する場所

`Axis1D` は X 成分で値を返します。`ActionSystem` は同じ操作の候補を単純に足さず、長さが最大の値を採用します。そこで x と y を別の操作にしてから合成しました。1 本のスティックには `Axis2D` を使えます。

直前の方向で経過時間ぶん進み、今回の入力で次の方向を決めます。ブラウザーの更新間隔ではなく秒数を使うのは[コインランの移動](../game/movement.md)と同じです。

## チャレンジ：速度を 2 倍にする

<!-- docs:hint -->

端で止まらないよう、最初の位置から試します。

<!-- docs:answer -->

200 px/s なら 0.5 秒で距離 100 です。各軸の増加は約 70.7 ですが、Y は 150 で止まります。画面端を無視した距離とはわずかに異なります。

<!-- docs:end -->

次へ：[デバイスの選択](devices.md) ／ [入力の目次](README.md)
