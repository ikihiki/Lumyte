# ボタンのしきい値：半押しで連打しない

アナログのトリガーをボタンとして使います。押したときと離したときで境界を変えると、小さな揺れによる連打を抑えられます。

## Playground

トリガーを 0 から 0.50 にしてもオフです。0.70 まで上げて 0.50 に戻すと今度はオンです。下のボタンで同じ値を正確に送れます。

<!-- lumyte:example id=threshold kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

int pressPercent = 70;
ActionProfile Build() => new([new("fire", ActionValueKind.Button)], [
    new("trigger", "fire", "game", InputControl.ForControllerTrigger(ControllerTrigger.Right),
        Vector2.One, PressThreshold: pressPercent / 100f, ReleaseThreshold: 0.30f)
], [new("game")], []);
var pad = preview.Input;
var actions = pad.Connect("Trigger", Build());
pad.Slider(nameof(pressPercent), "押す境界 (%)", pressPercent, 40, 100, 10, n =>
{
    pressPercent = n;
    actions.QueueProfile(Build());
});
bool Firing() => actions.GetState("fire").Value.X > 0;
preview.Text("発射", Firing);
preview.Button("0.70", () => pad.Send("Trigger", 0.70));
preview.Button("0.50", () => pad.Send("Trigger", 0.50));
preview.Button("0.30", () => pad.Send("Trigger", 0.30));
preview.Button("0 に戻す", () => pad.Send("Trigger"));
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("0.50");
if (Firing()) throw new InvalidOperationException("Too soon");
preview.Invoke("0.70");
preview.Invoke("0.50");
if (!Firing()) throw new InvalidOperationException("Hysteresis");
preview.Invoke("0.30");
if (Firing()) throw new InvalidOperationException("Release");
```

## 2 つの境界

未押下では `PressThreshold` **以上**で押下に、押下中は `ReleaseThreshold` **以下**で解放になります。解放側の値は押下側より小さくします。設定を変更したら「0 に戻す」で一度完全に離してから試してください。下のボタンは教材用の固定入力で、実機の位置を変えるものではありません。

## チャレンジ：同じ 0.50 で結果が変わる理由

<!-- docs:hint -->

直前に 0.70 まで上げたか確認してください。

<!-- docs:answer -->

境界の間では直前の押下状態を維持します。押す境界を 50% に下げた場合は、0 から 0.50 にした時点で発射になります。

<!-- docs:end -->

次へ：[方向入力](movement.md) ／ [入力の目次](README.md)
