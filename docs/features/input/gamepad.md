# ゲームパッド：ボタン、スティック、トリガー

決定は押下、移動は二次元の方向、アクセルは一方向の量です。種類の違う入力をすべてボタンに変換すると、倒した量が失われます。

## Playground

画面の South、格子、トリガーを試します。実機では「実機を使う」を選択してからパッドのボタンを押します。標準配列のパッドが必要です。

<!-- lumyte:example id=gamepad kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;

var pad = preview.Input;
bool confirm = false;
Vector2 move = Vector2.Zero;
float throttle = 0;
pad.Listen("South Stick Trigger Gamepad", (batch, _) =>
{
    foreach (var record in batch.Span)
    {
        if (record.Data is ControllerButtonData { Button: ControllerButton.South } button) confirm = button.IsDown;
        if (record.Data is ControllerStickData { Stick: ControllerStick.Left } stick) move = stick.Value;
        if (record.Data is ControllerTriggerData { Trigger: ControllerTrigger.Right } trigger) throttle = trigger.Value;
        if (record.Data is FocusData { IsFocused: false }) { confirm = false; move = Vector2.Zero; throttle = 0; }
    }
});
preview.Text("決定", () => confirm);
preview.Text("左スティック", () => $"{move.X:F2}, {move.Y:F2}");
preview.Text("右トリガー", () => throttle.ToString("F2"));
```

<!-- lumyte:verify -->
```csharp
pad.Send("South", 1);
pad.Send("Stick", 0.5, -1);
pad.Send("Trigger", 0.75);
if (!confirm || move.Y != -1 || throttle != 0.75f) throw new InvalidOperationException("Pad");
pad.Send("Blur");
if (confirm || move != Vector2.Zero || throttle != 0) throw new InvalidOperationException("Release");
```

## ボタンの名前を位置で読む

`South` は右側のボタン群の下側を指します。ブラウザーのこの教材では標準マッピングのボタン 0、左スティックは軸 0・1、右トリガーはボタン 7 の値を使います。機種によって印字が異なるので名前だけで判断しません。実機を接続できない場合も、画面の操作から同じ型の入力を渡せます。

## チャレンジ：アクセルを半分だけ踏む

<!-- docs:hint -->

ボタンの判定ではなくトリガーの値を調べます。

<!-- docs:answer -->

トリガーを中央に合わせると約 0.50 になります。段階を保って使うならこの値を速度に掛けます。

<!-- docs:end -->

次へ：[Action と Binding](actions.md) ／ [入力の目次](README.md)
