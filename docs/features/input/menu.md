# UI とゲーム：ポーズを一度だけ切り替える

ゲームを止めても再開操作は残します。画面を開く入力と画面を閉じる入力を共通の操作にまとめます。

## Playground

Escape を押してポーズし、Start で再開します。「押したまま 1 秒」で二重に切り替わらないことを確認します。

<!-- lumyte:example id=menu kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

var pad = preview.Input;
var profile = new ActionProfile([new("pause", ActionValueKind.Button)], [
    new("escape", "pause", "game", InputControl.ForKey(Key.Escape), Vector2.One),
    new("start", "pause", "game", InputControl.ForControllerButton(ControllerButton.Start), Vector2.One)
], [new("game")], []);
var actions = pad.Connect("Escape Start Gamepad", profile);
bool paused = false;
int changes = 0;
actions.Changed += e =>
{
    if (e.Phase != ActionPhase.Started) return;
    paused = !paused;
    changes++;
};
preview.Button("押したまま 1 秒", () => pad.Tap("Escape", 1000));
preview.Text("画面", () => paused ? "ポーズ" : "プレイ中");
preview.Text("切り替え回数", () => changes);
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("押したまま 1 秒");
if (changes != 1 || !paused) throw new InvalidOperationException("Hold once");
pad.Tap("Start");
if (paused || changes != 2) throw new InvalidOperationException("Resume");
```

## 毎フレームの値ではなく変化を読む

`GetState` を毎フレーム調べて 1 なら反転する、という書き方は押している間ずっと画面を切り替えます。この例は `Started` のときだけ反転します。実際の[ゲームメニュー](../ui/tutorial/game.md#example-game-commands)では共通の操作を残し、ほかの操作だけを Context で切り替えると、ポーズ中も再開できます。

## チャレンジ：開いた直後に閉じないようにする

<!-- docs:hint -->

メニュー側で再び値を読んでいないかを調べます。

<!-- docs:answer -->

処理する場所を一つに絞り、画面側へは確定した `paused` だけを渡します。

<!-- docs:end -->

次へ：[押下を認識する](press.md) ／ [入力の目次](README.md)
