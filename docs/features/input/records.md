# 入力記録を ActionSystem に渡す

ゲームループの 1 回の更新で、押下と解放の両方が届くことがあります。最後の値だけでは、その間に起きた操作は分かりません。

## Playground

「同じ更新で押して離す」を押します。最後の値は 0 でも、開始が記録されます。「空の更新」で時刻だけ進むことも確認します。

<!-- lumyte:example id=records kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

var profile = new ActionProfile([new("fire", ActionValueKind.Button)],
    [new("shot", "fire", "game", InputControl.ForKey(Key.J), Vector2.One)],
    [new("game")], []);
var actions = new ActionSystem(profile);
preview.Own(actions);
actions.QueueContextActivation("game");
int starts = 0;
ulong sequence = 0;
TimeSpan now = TimeSpan.Zero;
actions.Changed += e => { if (e.Phase == ActionPhase.Started) starts++; };
preview.Button("同じ更新で押して離す", () =>
{
    InputRecord[] batch = [
        new(new(1), ++sequence, now, new KeyData(Key.J, true, false)),
        new(new(1), ++sequence, now, new KeyData(Key.J, false, false))
    ];
    actions.Advance(batch, now);
});
preview.Button("空の更新", () =>
{
    now += TimeSpan.FromMilliseconds(100);
    actions.Advance(ReadOnlyMemory<InputRecord>.Empty, now);
});
preview.Text("最後の値", () => actions.GetState("game", "fire").Value.X);
preview.Text("開始した回数", () => starts);
preview.Text("記録番号", () => sequence);
preview.Text("時刻 (ms)", () => now.TotalMilliseconds);
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("同じ更新で押して離す");
preview.Invoke("空の更新");
if (starts != 1 || sequence != 2 || actions.GetState("fire").Value.X != 0 || now.TotalMilliseconds != 100) throw new InvalidOperationException("Edges");
```

## 実際のループに置き換える

実機では `IInputSource` から `InputSystem` に届いたものを使います。初期化時に一度だけ `input.Recorded += records.Add;` を登録し、更新ごとに次を行います。

1. 前回の `records` を空にして `input.Update()` を呼ぶ。
2. `actions.Advance(records.ToArray(), input.ElapsedTime)` で全デバイスの記録を到着順に渡す。
3. `GetState` や認識結果をゲームの更新に使う。

`Sequence` はシステム全体で増加し、`RecordedAt` は直前の更新時刻以上、今回の時刻以下です。同時刻でも番号は別です。見本はウィンドウを持たない例です。ウィンドウを指定した場合は `StateWindowId` が一致する入力を扱います。接続コードは[手元での実行と検証](README.md#手元での実行と検証)にあります。

## チャレンジ：前回の配列も渡してよい？

<!-- docs:hint -->

配列の先頭の番号に注目します。

<!-- docs:answer -->

同じ番号を再度渡すことはできません。新しい入力がないときは空の配列を渡します。長押しなどの時間判定は進みます。

<!-- docs:end -->

次へ：[キーボード](keyboard.md) ／ [入力の目次](README.md)
