# 線分を引く（DrawLine）

`DrawLine` は始点と終点を 1 本の直線で結びます。区切り線や、地図上の 2 点を結ぶガイドに使います。

## Playground

白い点が始点と終点です。プレビューをクリックするか、`endX` と `endY` を動かして終点を移します。`lineWidth` を大きくして `cap` を切り替え、白い点より先に線がどこまで伸びるか見てください。

<!-- lumyte:example id=line kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

int endX = 264;
int endY = 52;
int lineWidth = 18;
LineCap2D cap = LineCap2D.Round;

void Draw(Canvas2D canvas)
{
    canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
    var start = new Vector2(36, 128);
    var end = new Vector2(endX, endY);
    var style = new StrokeStyle2D { Width = lineWidth, Cap = cap };
    canvas.DrawLine(start, end, SRgba<float>.SkyBlue, style);
    canvas.FillCircle(start, 3, SRgba<float>.White);
    canvas.FillCircle(end, 3, SRgba<float>.White);
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(endX, endY), SRgba<float>.SkyBlue, revision),
    pointerMove: p =>
    {
        endX = Math.Clamp((int)MathF.Round(p.X), 64, 292);
        endY = Math.Clamp((int)MathF.Round(p.Y), 28, 152);
        revision++;
    },
    caption: () => $"終点 ({endX}, {endY}) ・ 幅 {lineWidth} ・ 端 {cap}");
```

<!-- lumyte:verify -->
```csharp
example.MovePointer(new Vector2(80, 45));
if (example.Snapshot.Position != new Vector2(80, 45) || example.Record().Count != 4) throw new InvalidOperationException("Line endpoint");
example.MovePointer(Vector2.Zero);
if (example.Snapshot.Position != new Vector2(64, 28)) throw new InvalidOperationException("Endpoint bounds");
```

## 引数

`DrawLine(start, end, color, style)` は、2 つの `Vector2` を結ぶ線を `SRgba<float>` で描きます。`color` の代わりに `PaintGraph2D` を渡して、線の途中で色を変えることもできます。

`style` は `StrokeStyle2D` です。`Width` は 0 より大きい有限値で、既定値は 1 です。線は始点と終点を結ぶ中心線の両側に、幅の半分ずつ広がります。

## 水平線を引く

`endY` を始点と同じ 128 に合わせます。幅が 18 なら、上端は Y = 119、下端は Y = 137 です。縦線を引くときは、代わりに始点と終点の X をそろえます。

## 端の形を選ぶ（Cap）

- `Butt`（既定）：端点で切ります。目盛りなど、指定した長さに収めたいときに使います。
- `Square`：幅の半分だけ先まで四角く伸びます。
- `Round`：端点を中心に半円を付けます。幅 18 なら先端は端点から 9 先です。

端点を共有しても、別々の `DrawLine` の間には接合部ができません。折れ線の角まで指定するなら、1 本のパスとして描きます。

次へ：[折れ線をつなぐ](strokes.md) ／ [曲線の補助線に使う](curves.md)
