# MultiTap：ダブルタップでダッシュする

同じ操作が短い時間に 2 回始まったらダッシュします。押して離すまでの長さだけでなく、押し始めた時刻同士の差が大切です。

## Playground

「200 ms 間隔」と「400 ms 間隔」を順に押します。初期値の 300 ms では前者だけ成立します。J を素早く 2 回押しても試せます。

<!-- lumyte:example id=multi-tap kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

int windowMs = 300;
var pad = preview.Input;
ActionProfile Build() => new([new("first", ActionValueKind.Button)], [
    new("j", "first", "game", InputControl.ForKey(Key.J), Vector2.One)
], [new("game")], [
    new("dash", "game", RecognitionKind.MultiTap, ["first"],
        TimeSpan.FromMilliseconds(windowMs), TapCount: 2)
]);
var actions = pad.Connect("J", Build());
int count = 0;
actions.Recognized += e => { if (e.RecognitionId == "dash") count++; };
preview.Text("認識回数", () => count);
preview.Text("J を押下中", () => actions.GetState("first").Value.X > 0);
pad.Slider(nameof(windowMs), "判定時間 (ms)", windowMs, 100, 1000, 50, n =>
{
    windowMs = n;
    actions.QueueProfile(Build());
});
void Pair(int gap)
{
    pad.Step(1100);
    pad.Tap("J");
    pad.Step(gap);
    pad.Tap("J");
}
preview.Button("200 ms 間隔", () => Pair(200));
preview.Button("400 ms 間隔", () => Pair(400));
```

<!-- lumyte:verify -->
```csharp
Pair(200);
Pair(400);
if (count != 1) throw new InvalidOperationException("Interval");
pad.Send("Setting", 400);
Pair(400);
if (count != 2) throw new InvalidOperationException("Inclusive interval");
```

## 最初の押下から測る

`TapCount` は必要な開始回数です。`Window` 以内に回数がそろうと成立し、次の組を待ちます。1 回目を離さず押し続けても開始は増えません。3 回以上の設定でも、最後の 2 回だけでなく組の先頭から測ります。固定例では前の試行が混ざらないように 1.1 秒進めてから入力しています。

## チャレンジ：400 ms の間隔を許可する

<!-- docs:hint -->

判定時間と間隔が等しい場合を試します。

<!-- docs:answer -->

判定時間を 400 ms に変更すると「400 ms 間隔」でも認識します。

<!-- docs:end -->

次へ：[Chord](chord.md) ／ [入力の目次](README.md)
