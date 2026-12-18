# デバイスを選択する：誰の入力を受けるか

複数の機器で同じ操作ができても、メニューでは特定の機器だけに反応させたいことがあります。割り当てを消さずに対象を絞ります。

## Playground

J と South を順番に押してから「パッドのみ」にします。J の記録が残っても、決定回数は増えません。

<!-- lumyte:example id=devices kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

var pad = preview.Input;
var profile = new ActionProfile([new("ok", ActionValueKind.Button)], [
    new("keyboard", "ok", "game", InputControl.ForKey(Key.J), Vector2.One),
    new("controller", "ok", "game", InputControl.ForControllerButton(ControllerButton.South), Vector2.One)
], [new("game")], []);
var actions = pad.Connect("J South Gamepad", profile);
int count = 0;
string mode = "両方";
actions.Changed += e => { if (e.Phase == ActionPhase.Started) count++; };
preview.Button("パッドのみ", () =>
{
    actions.QueueDevices([new InputDeviceId(2)]);
    pad.Step(0);
    mode = "パッドのみ";
});
preview.Button("両方", () =>
{
    actions.QueueDevices([new InputDeviceId(1), new InputDeviceId(2)]);
    pad.Step(0);
    mode = "両方";
});
preview.Text("受付", () => mode);
preview.Text("決定回数", () => count);
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("パッドのみ");
pad.Tap("J");
if (count != 0) throw new InvalidOperationException("Filtered keyboard");
pad.Tap("South");
preview.Invoke("両方");
pad.Tap("J");
if (count != 2) throw new InvalidOperationException("Device set");
```

## ID は実行時の情報

`QueueDevices` は次の `Advance` から対象を変えます。ここでは教材がキーボードを 1、パッドを 2 として渡します。実際のアプリではこの番号を決め打ちせず `InputSystem.DeviceInfos` で接続中の機器を調べます。機器を分けることと、操作に別名を付けることは別です。

## チャレンジ：キーボードだけを受け付ける

<!-- docs:hint -->

`QueueDevices` に残す ID を考えます。

<!-- docs:answer -->

この教材では `actions.QueueDevices([new InputDeviceId(1)])` です。次の更新後は J でだけ決定できます。

<!-- docs:end -->

次へ：[Context の優先順位](contexts.md) ／ [入力の目次](README.md)
