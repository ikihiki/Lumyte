# 矩形を塗る（FillRect）

`FillRect` は左上の位置と幅・高さを指定して、長方形を塗ります。画面の背景やパネル、残量ゲージのように直線だけで囲まれた領域に使います。

## Playground

`width` と `height` を動かしても、白い点は矩形の中心に残ります。プレビューをクリックすると、その位置が四隅の一つになるように大きさが変わります。`fill` で塗り色も選べます。

<!-- lumyte:example id=rect kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

int width = 192;
int height = 72;
SRgba<float> fill = new SRgba<float>(0.17f, 0.81f, 0.74f, 1);

void Draw(Canvas2D canvas)
{
    canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
    var rect = new Rect2D(160 - width / 2f, 90 - height / 2f, width, height);
    canvas.FillRect(rect, fill);
    canvas.FillCircle(new Vector2(160, 90), 3, SRgba<float>.White);
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(width, height), fill, revision),
    pointerMove: p =>
    {
        width = Math.Clamp((int)MathF.Round(2 * MathF.Abs(p.X - 160)), 1, 320);
        height = Math.Clamp((int)MathF.Round(2 * MathF.Abs(p.Y - 90)), 1, 180);
        revision++;
    },
    caption: () => $"幅 {width} ・ 高さ {height}");
```

<!-- lumyte:verify -->
```csharp
example.MovePointer(new Vector2(80, 45));
if (example.Snapshot.Position != new Vector2(160, 90) || example.Record().Count != 3) throw new InvalidOperationException("Centered rectangle");
example.MovePointer(new Vector2(160, 90));
if (example.Snapshot.Position != Vector2.One) throw new InvalidOperationException("Minimum size");
```

## 引数

`FillRect(rect, color)` の `rect` は `Rect2D(X, Y, Width, Height)` です。右下の座標ではなく、**左上からどれだけ広げるか**を後ろの 2 引数に渡します。幅と高さは 0 以上の有限値です。

`color` には `SRgba<float>` を渡します。単色の代わりに `FillRect(rect, paint)` で `PaintGraph2D` を渡すと、同じ範囲を[グラデーション](gradients.md)で塗れます。

## 中心を固定する

中心の X から幅の半分を、Y から高さの半分を引くと左上が求まります。初期値なら左上は (64, 54)、右下は (256, 126) です。`2f` で割るのは、奇数の幅でも 0.5 の端数を残すためです。

## 左端を固定する

残量ゲージなら左上を動かさず、`Width` だけを変えます。たとえば左端が X = 64、最大幅が 192 のとき、残量 50% なら幅は 96、右端は X = 160 です。空のゲージを先に塗り、その上に残量分を重ねます。

次へ：[角を丸める](rounded-rect.md) ／ [円を塗る](paint.md) ／ [矩形で切り抜く](clip.md)
