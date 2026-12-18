# Context の優先順位と排他制御

同じ J キーをゲームでは攻撃、メニューでは決定に使います。優先順位を上げるだけでは、下の場面に入力が届くことがあります。

## Playground

J を 1 回押してから「メニューを開く」→ J の順で押します。次に「ゲームへ戻る」→ J と試します。

<!-- lumyte:example id=contexts kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

var pad = preview.Input;
var profile = new ActionProfile([
    new("attack", ActionValueKind.Button), new("accept", ActionValueKind.Button)
], [
    new("sword", "attack", "game", InputControl.ForKey(Key.J), Vector2.One),
    new("ok", "accept", "menu", InputControl.ForKey(Key.J), Vector2.One)
], [new("game"), new("menu", Priority: 10, Exclusive: true)], []);
var actions = pad.Connect("J", profile);
int attacks = 0, accepts = 0;
bool menu = false;
actions.Changed += e =>
{
    if (e.Phase != ActionPhase.Started) return;
    if (e.ActionId == "attack") attacks++;
    if (e.ActionId == "accept") accepts++;
};
preview.Button("メニューを開く", () => { actions.QueueContextActivation("menu"); pad.Step(0); menu = true; });
preview.Button("ゲームへ戻る", () => { actions.QueueContextDeactivation("menu"); pad.Step(0); menu = false; });
preview.Text("画面", () => menu ? "メニュー" : "ゲーム");
preview.Text("攻撃", () => attacks);
preview.Text("決定", () => accepts);
```

<!-- lumyte:verify -->
```csharp
pad.Tap("J");
preview.Invoke("メニューを開く");
pad.Tap("J");
preview.Invoke("ゲームへ戻る");
pad.Tap("J");
if (attacks != 2 || accepts != 1) throw new InvalidOperationException("Exclusive menu");
```

## 予約と反映の間

`Priority` が高い順、同じなら後から有効にした順で評価されます。`Exclusive` が有効な Context が使う入力は、それより後の Context に渡りません。メニューで割り当てていないキーまで自動で無効になるわけではありません。

`QueueContextActivation` は有効化の予約です。この例では `pad.Step(0)` で、時刻を変えずに空の更新を渡します。ゲーム全体の進行を止める場合は[ワールドの更新](../game/worlds.md)も切り替えます。

## チャレンジ：メニューを開いたまま J を押すと攻撃も出てしまう

<!-- docs:hint -->

優先順位のほかに、下へ入力を渡さない設定が必要です。

<!-- docs:answer -->

`menu` の `Exclusive: true` を確認し、競合する J をメニュー側にも割り当てます。

<!-- docs:end -->

次へ：[ポーズ切り替え](menu.md) ／ [入力の目次](README.md)
