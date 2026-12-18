# Sequence：決まった順番でコマンドを入力する

J のあとに K を押すと技が出ます。2 つを同時に押し続ける必要はありません。

## Playground

「K → J」のあとに「J → K」を押します。正しい順でだけ認識回数が増えます。時間を 100 ms に下げて同じ順で試します。

<!-- lumyte:example id=sequence kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

int windowMs = 500;
var pad = preview.Input;
ActionProfile Build() => new([new("first", ActionValueKind.Button), new("second", ActionValueKind.Button)], [
    new("j", "first", "game", InputControl.ForKey(Key.J), Vector2.One),
    new("second-key", "second", "game", InputControl.ForKey(Key.K), Vector2.One)
], [new("game")], [
    new("combo", "game", RecognitionKind.Sequence, ["first", "second"],
        TimeSpan.FromMilliseconds(windowMs))
]);
var actions = pad.Connect("J K", Build());
int count = 0;
actions.Recognized += e => { if (e.RecognitionId == "combo") count++; };
preview.Text("認識回数", () => count);
preview.Text("J を押下中", () => actions.GetState("first").Value.X > 0);
pad.Slider(nameof(windowMs), "判定時間 (ms)", windowMs, 100, 1000, 50, n =>
{
    windowMs = n;
    actions.QueueProfile(Build());
});
void Pair(string first, string second)
{
    pad.Step(1100);
    pad.Tap(first);
    pad.Step(200);
    pad.Tap(second);
}
preview.Button("K → J", () => Pair("K", "J"));
preview.Button("J → K", () => Pair("J", "K"));
```

<!-- lumyte:verify -->
```csharp
Pair("K", "J");
if (count != 0) throw new InvalidOperationException("Order");
Pair("J", "K");
pad.Send("Setting", 100);
Pair("J", "K");
if (count != 1) throw new InvalidOperationException("Sequence timing");
```

## 順番と制限時間

`Actions` に記載した順に `Started` を追います。先頭から最後までが `Window` を超えると前の途中経過は使えません。定義に含まれる別の操作が期待した順番と違う場合、先頭に一致するかを改めて調べます。無関係な操作まですべて失敗条件になるわけではありません。

## チャレンジ：順番が合っても成立しないのはなぜ？

<!-- docs:hint -->

固定操作は両方とも間隔が 200 ms です。

<!-- docs:answer -->

100 ms では 2 個目が間に合いません。200 ms 以上にすると J → K だけが認識されます。

<!-- docs:end -->

次へ：[入力バッファ](buffer.md) ／ [入力の目次](README.md)
