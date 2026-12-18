# キーボード：押した瞬間と押している間

ジャンプは押した瞬間だけ、移動は押している間ずっと反応させます。OS のキーリピートで回数を増やさない例です。

## Playground

操作欄を選び **J** を長く押したあと、離してもう一度押します。画面の J でも試せます。「リピート込み」で一度の押下を再現します。

<!-- lumyte:example id=keyboard kind=signals -->
```csharp
using Lumyte.Input.Abstractions;

var pad = preview.Input;
bool held = false;
int presses = 0;
void Read(InputData data)
{
    if (data is KeyData { Key: Key.J, IsRepeat: false } key)
    {
        if (key.IsDown && !held) presses++;
        held = key.IsDown;
    }
    if (data is FocusData { IsFocused: false } or KeyCanceledData { Key: Key.J }) held = false;
}
pad.Listen("J", (batch, _) =>
{
    foreach (var record in batch.Span) Read(record.Data);
});
preview.Button("リピート込み", () =>
{
    pad.Send("J", 1);
    Read(new KeyData(Key.J, true, true));
    pad.Send("J", 0);
});
preview.Text("押している", () => held);
preview.Text("押した回数", () => presses);
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("リピート込み");
if (held || presses != 1) throw new InvalidOperationException("Repeat");
pad.Send("J", 1);
pad.Send("Blur");
if (held || presses != 2) throw new InvalidOperationException("Focus");
```

## フォーカスを失ったら解除する

キーを離す前に別の画面へ移ると、対応する解放を受け取れないことがあります。フォーカス喪失やキャンセルを無視すると、移動し続ける原因になります。見本は操作欄にフォーカスがある間だけ表示されたキーを受け取ります。日本語の文章入力はキーの列から組み立てず、[UI の入力](../ui/concepts/input.md)と区別します。

## チャレンジ：J を長押ししてから別の場所を押す

<!-- docs:hint -->

解放が届かなかった場合の分岐を探します。

<!-- docs:answer -->

操作欄の外へフォーカスを移すと押下状態は解除されます。新しい押下がないので回数は増えません。

<!-- docs:end -->

次へ：[マウス](mouse.md) ／ [入力の目次](README.md)
