# Action と Binding：同じ操作に名前を付ける

ゲームのコードでは「どのボタンか」より「何をしたいか」を読みます。ジャンプをキーボードとゲームパッドの両方に割り当てます。

## Playground

画面の Space または South を押し、`jump` が 1 になるのを確認します。「順番に押す」で 2 通りの入力をまとめて試せます。

<!-- lumyte:example id=actions kind=signals -->
```csharp
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

var jump = Compose.Action("jump", ActionValueKind.Button);
var keyboard = Compose.Binding(id: "keyboard", actionId: jump, control: InputControl.ForKey(Key.Space));
var controller = Compose.Binding(id: "controller", actionId: jump,
    control: InputControl.ForControllerButton(ControllerButton.South));
var game = Compose.Context(id: "game")[
    Compose.Context.Actions()[jump],
    Compose.Context.Bindings()[keyboard, controller]];
var profile = Compose.Profile()[game].Build();
var pad = preview.Input;
var actions = pad.Connect("Space South Gamepad", profile);
int count = 0;
actions.Changed += e => { if (e.Phase == ActionPhase.Started) count++; };
preview.Text("jump", () => actions.GetState(game, jump).Value.X);
preview.Text("開始", () => count);
preview.Button("順番に押す", () => { pad.Tap("Space"); pad.Tap("South"); });
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("順番に押す");
if (count != 2 || actions.GetState(game, jump).Value.X != 0) throw new InvalidOperationException("Logical jump");
```

## 定義と実行を分ける

- `Action` は操作名と値の種類です。押すか離すかなら `Button`、量なら `Axis1D`、方向なら `Axis2D` を選びます。
- `Binding` は操作を物理的な入力に結びます。設定画面から特定の割り当てを編集するために別々の ID を付けます。
- `Context` は操作を使う場面です。`Build()` は定義を `ActionProfile` にまとめます。`GetState(game, jump)` には定義そのものを渡せます。

以降の例は構成の差が見えるように `ActionProfile` を直接作る場合もあります。どちらも `ActionSystem` に渡す設定です。

## チャレンジ：J にも対応させる

<!-- docs:hint -->

新しい Action が必要でしょうか。

<!-- docs:answer -->

`InputControl.ForKey(Key.J)` の Binding を追加して同じ `jump` を指定します。教材の入力欄にも J を表示するなら `pad.Connect` のキー一覧に追加します。

<!-- docs:end -->

次へ：[押下と解放のしきい値](threshold.md) ／ [入力の目次](README.md)
