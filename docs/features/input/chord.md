# Chord：2 つのボタンを同時押しする

短い間隔で押し始め、かつ両方を押している瞬間が必要な操作です。片方だけを離すと重なりがなくなります。

## Playground

「交互に押す」と「重ねて押す」を比べます。続いて「K と L を切り替え」を押し、J と L を同時に押してみましょう。

<!-- lumyte:example id=chord kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

int windowMs = 250;
bool useL = false;
var pad = preview.Input;
ActionProfile Build() => new([new("first", ActionValueKind.Button), new("second", ActionValueKind.Button)], [
    new("j", "first", "game", InputControl.ForKey(Key.J), Vector2.One),
    new("second-key", "second", "game", InputControl.ForKey(useL ? Key.L : Key.K), Vector2.One)
], [new("game")], [
    new("special", "game", RecognitionKind.Chord, ["first", "second"],
        TimeSpan.FromMilliseconds(windowMs))
]);
var actions = pad.Connect("J K L", Build());
int count = 0;
actions.Recognized += e => { if (e.RecognitionId == "special") count++; };
preview.Text("認識回数", () => count);
preview.Text("J を押下中", () => actions.GetState("first").Value.X > 0);
pad.Slider(nameof(windowMs), "判定時間 (ms)", windowMs, 100, 1000, 50, n =>
{
    windowMs = n;
    actions.QueueProfile(Build());
});
preview.Text("組み合わせ", () => useL ? "J + L" : "J + K");
pad.ToggleButton(nameof(useL), "K と L を切り替え", useL, enabled =>
{
    useL = enabled;
    actions.QueueProfile(Build());
    pad.Step(0);
});
preview.Button("交互に押す", () => { pad.Tap("J"); pad.Tap(useL ? "L" : "K"); });
preview.Button("重ねて押す", () =>
{
    pad.Send("J", 1);
    pad.Step(150);
    pad.Tap(useL ? "L" : "K");
    pad.Send("J");
});
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("交互に押す");
if (count != 0) throw new InvalidOperationException("Overlap required");
preview.Invoke("重ねて押す");
preview.Invoke("K と L を切り替え");
preview.Invoke("重ねて押す");
if (count != 2) throw new InvalidOperationException("Chord");
pad.Send("Setting", 100);
preview.Invoke("重ねて押す");
if (count != 2) throw new InvalidOperationException("Outside chord window");
```

## 重なりと時間差

`Chord` は指定した Action がすべて押下中で、最後と最初の押下時刻の差が `Window` 以下なら成立します。順番は問いません。時間を変更するときは一度すべてのキーを離してください。

「C# コードを表示」を開くと、組み合わせは `useL`、判定時間は `windowMs` の初期値に反映されます。画面の仮想キーは別々の指で押せます。マウスが 1 個しかなくても、固定操作のボタンなら押下の重なりを再現できます。

## チャレンジ：時間を十分長くすれば交互に押してもよい？

<!-- docs:hint -->

2 個目を押す前に 1 個目を離すかどうかに注目します。

<!-- docs:answer -->

成立しません。重ならない順番を判定する場合は `Sequence` です。

<!-- docs:end -->

次へ：[Sequence](sequence.md) ／ [入力の目次](README.md)
