# 角丸矩形を塗る（FillRoundedRect）

`FillRoundedRect` は矩形の四隅を同じ半径で丸めます。ボタンの背景から丸いバッジまで、外側の大きさを保ったまま角の形を変えられます。

## Playground

左は正方形、右は横長の矩形です。`cornerRadius` を 0、16、48 の順に変え、同じ半径で両端がどう変わるか見比べてください。プレビューの右側をクリックするほど角が丸くなります。`fill` は両方に使う色です。

<!-- lumyte:example id=rounded-rect kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

int cornerRadius = 16;
SRgba<float> fill = new SRgba<float>(1, 0.58f, 0.2f, 1);

void Draw(Canvas2D canvas)
{
    canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
    canvas.FillRoundedRect(new Rect2D(16, 42, 96, 96), cornerRadius, fill);
    canvas.FillRoundedRect(new Rect2D(128, 42, 176, 96), cornerRadius, fill);
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(cornerRadius, 0), fill, revision),
    pointerMove: p =>
    {
        cornerRadius = Math.Clamp((int)MathF.Round(48 * p.X / 320), 0, 48);
        revision++;
    },
    caption: () => $"角の半径 {cornerRadius}");
```

<!-- lumyte:verify -->
```csharp
example.MovePointer(new Vector2(80, 45));
if (example.Snapshot.Position.X != 12 || example.Record().Count != 3) throw new InvalidOperationException("Corner radius");
example.MovePointer(new Vector2(320, 90));
if (example.Snapshot.Position.X != 48) throw new InvalidOperationException("Capsule");
```

## 引数

`FillRoundedRect(rect, radius, color)` の `rect` は丸める前の矩形です。`radius` は 0 以上の有限値で、角の円弧の半径を論理座標で指定します。`color` は `SRgba<float>` です。`FillRoundedRect(rect, radius, paint)` なら `PaintGraph2D` も使えます。

## 四角・角丸・カプセル

- 半径 0 では [FillRect](rect.md) と同じ四角になります。
- 半径 16 では、各頂点から辺に沿って 16 進んだところで直線と円弧がつながります。
- 半径 48 では高さ 96 の半分に達します。左は円に、右は左右の端が半円のカプセル形になります。

描画時の半径の上限は **短い辺の半分** です。これを超える値を渡しても、それ以上は丸くなりません。たとえば高さ 32 の横長のボタンなら半径 16 で十分です。

## 角を丸めても中身は切り抜かれない

この命令で丸くなるのは塗った背景だけです。後から画像を重ねれば、四隅にも画像が出ます。中身も切り抜くには、丸みを付けた輪郭を用意し、[ClipPath](clip-path.md) の後で画像を描きます。

次へ：[円を中心と半径で指定する](paint.md) ／ [角丸の背景に色の変化を付ける](gradients.md)
