# Hold：長押しでチャージする

一定時間だけ押し続けたときにチャージ完了を通知します。押し続けている毎フレームではなく、境界に達したときに 1 回だけ成立します。

## Playground

判定時間は 500 ms です。「499 ms」では認識されず、「500 ms」では認識されます。J を実際に押し続けると、離す前に回数が増えます。

<!-- lumyte:example id=hold kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

int windowMs = 500;
var pad = preview.Input;
ActionProfile Build() => new([new("first", ActionValueKind.Button)], [
    new("j", "first", "game", InputControl.ForKey(Key.J), Vector2.One)
], [new("game")], [
    new("charge", "game", RecognitionKind.Hold, ["first"],
        TimeSpan.FromMilliseconds(windowMs))
]);
var actions = pad.Connect("J Clock", Build());
int count = 0;
actions.Recognized += e => { if (e.RecognitionId == "charge") count++; };
preview.Text("認識回数", () => count);
preview.Text("J を押下中", () => actions.GetState("first").Value.X > 0);
pad.Slider(nameof(windowMs), "判定時間 (ms)", windowMs, 100, 1000, 50, n =>
{
    windowMs = n;
    actions.QueueProfile(Build());
});
preview.Button("499 ms", () => pad.Tap("J", 499));
preview.Button("500 ms", () => pad.Tap("J", 500));
preview.Button("1 秒", () => pad.Tap("J", 1000));
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("499 ms");
if (count != 0) throw new InvalidOperationException("Early hold");
preview.Invoke("500 ms");
preview.Invoke("1 秒");
if (count != 2) throw new InvalidOperationException("Boundary");
pad.Send("Setting", 400);
preview.Invoke("499 ms");
if (count != 3) throw new InvalidOperationException("Short hold");
```

## 入力が来なくても時計を進める

`ActionSystem.Advance` に空の記録を渡してもタイマーは進みます。認識結果の `At` は判定したフレームの末尾ではなく、押した時刻に `Window` を足した時刻です。解放と境界が同時なら、先に時間判定が行われます。

時間の変更は次の試行に使います。実際に手を離す時刻には誤差があるので、境界の確認には固定時間のボタンが便利です。

## チャレンジ：短い押下でも成立させる

<!-- docs:hint -->

スライダーを 400 ms に下げます。

<!-- docs:answer -->

「499 ms」でも認識されます。「1 秒」のような長い押下でも成立は 1 回です。

<!-- docs:end -->

次へ：[MultiTap](multi-tap.md) ／ [入力の目次](README.md)
