# マウス：座標とクリックを分ける

カーソルの位置を更新するたびに発射すると、ドラッグだけで弾を使い切ってしまいます。位置は移動で、発射はボタンを押したときだけ記録します。

## Playground

格子の左側を押し、そのまま右へ動かします。指でも試せます。「中心で発射」なら座標が毎回同じになります。

<!-- lumyte:example id=mouse kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;

var pad = preview.Input;
Vector2 cursor = Vector2.Zero;
Vector2 shot = Vector2.Zero;
pad.Listen("Mouse", (batch, _) =>
{
    foreach (var record in batch.Span)
    {
        if (record.Data is MouseMoveData move) cursor = move.Position;
        if (record.Data is MouseButtonData { Button: MouseButton.Left, IsDown: true }) shot = cursor;
    }
});
preview.Button("中心で発射", () => { pad.Send("Move", 160, 80); pad.Tap("Mouse"); });
preview.Text("現在位置", () => $"{cursor.X:F0}, {cursor.Y:F0}");
preview.Text("発射位置", () => $"{shot.X:F0}, {shot.Y:F0}");
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("中心で発射");
pad.Send("Move", 220, 110);
if (cursor.X != 220 || shot != new Vector2(160, 80)) throw new InvalidOperationException("Click origin");
```

## 座標の基準

この見本は左上が (0, 0)、右下が (320, 160) の論理座標です。右が X の正、下が Y の正です。ブラウザー側で表示領域の左上を引き、表示サイズから論理サイズに換算します。`MouseButtonData` 自体は位置を持たないので、直前の `MouseMoveData` が必要です。

## チャレンジ：離した場所に発射する

<!-- docs:hint -->

ボタンの両端のどちらで位置をコピーしていますか。

<!-- docs:answer -->

`IsDown: false` で記録します。押し始めた位置と離した位置が必要なら、別々に残します。

<!-- docs:end -->

次へ：[タッチ](touch.md) ／ [入力の目次](README.md)
