# タッチ：複数の指とキャンセル

指が画面に触れた順番と離れる順番は同じとは限りません。`ContactId` で指ごとに位置を管理します。

## Playground

格子に指を置き、別の指を置いてから先の指だけを離します。マウスしかないときは「2 本から 1 本へ」を使います。

<!-- lumyte:example id=touch kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;

var pad = preview.Input;
var points = new Dictionary<TouchContactId, Vector2>();
pad.Listen("Touch", (batch, _) =>
{
    foreach (var record in batch.Span)
    {
        if (record.Data is FocusData { IsFocused: false }) points.Clear();
        if (record.Data is not TouchData touch) continue;
        if (touch.Phase == TouchPhase.Began ||
            (touch.Phase == TouchPhase.Moved && points.ContainsKey(touch.ContactId)))
            points[touch.ContactId] = touch.Position;
        else
            points.Remove(touch.ContactId);
    }
});
preview.Button("2 本から 1 本へ", () =>
{
    pad.Send("Touch.Began", 60, 50, contact: 101);
    pad.Send("Touch.Began", 220, 50, contact: 102);
    pad.Send("Touch.Ended", 60, 50, contact: 101);
});
preview.Button("残りをキャンセル", () => pad.Send("Touch.Canceled", contact: 102));
preview.Text("接触数", () => points.Count);
preview.Text("残っている ID", () => string.Join(", ", points.Keys.Select(id => id.Value)));
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("2 本から 1 本へ");
if (points.Count != 1 || !points.ContainsKey(new(102))) throw new InvalidOperationException("Contact");
preview.Invoke("残りをキャンセル");
if (points.Count != 0) throw new InvalidOperationException("Cancel");
```

## 終了と中断

`Began` で登録し、`Moved` で位置を更新します。`Ended` と `Canceled` はどちらも後片付けが必要ですが、中断を正常なタップとして確定してはいけません。操作面の中だけブラウザーのスクロールを止めています。

## チャレンジ：途中で指が消えたら？

<!-- docs:hint -->

「残りをキャンセル」の直後に残っている ID を調べます。

<!-- docs:answer -->

102 を削除するので接触数は 0 になります。以後、同じ ID の移動だけが届いても接触を作り直しません。

<!-- docs:end -->

次へ：[ペン](pen.md) ／ [入力の目次](README.md)
