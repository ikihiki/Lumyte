# Press：押した瞬間にジャンプする

ボタンの現在値を読むのではなく、操作が始まった瞬間にだけ反応します。

## Playground

J を一度押して離し、続けて「1 秒押し続ける」を試します。認識回数は押していた長さに関係なく、1 回ずつ増えます。

<!-- lumyte:example id=press kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

var pad = preview.Input;
ActionProfile Build() => new([new("first", ActionValueKind.Button)], [
    new("j", "first", "game", InputControl.ForKey(Key.J), Vector2.One)
], [new("game")], [
    new("jump", "game", RecognitionKind.Press, ["first"],
        TimeSpan.FromMilliseconds(200))
]);
var actions = pad.Connect("J", Build());
int count = 0;
actions.Recognized += e => { if (e.RecognitionId == "jump") count++; };
preview.Text("認識回数", () => count);
preview.Text("J を押下中", () => actions.GetState("first").Value.X > 0);
preview.Button("一瞬押す", () => pad.Tap("J"));
preview.Button("1 秒押し続ける", () => pad.Tap("J", 1000));
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("一瞬押す");
preview.Invoke("1 秒押し続ける");
if (count != 2) throw new InvalidOperationException("Press once");
```

## 操作の名前と認識の名前

`first` は J に割り当てた Action、`jump` はその開始を認識した結果です。`Press` は `Started` が届くとすぐ成立します。共通の定義に渡す正の `Window` は待ち時間ではありません。押しっぱなしで連射する場合は、別に経過時間を管理します。

## チャレンジ：0 秒で離したら？

<!-- docs:hint -->

押下と解放には違う記録番号が付きます。

<!-- docs:answer -->

「一瞬押す」でも 1 回です。解放時には認識を増やしません。

<!-- docs:end -->

次へ：[Hold](hold.md) ／ [入力の目次](README.md)
