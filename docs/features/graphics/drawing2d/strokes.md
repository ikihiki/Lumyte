# 線の太さ・線端・接合（StrokePath）

`StrokePath` はパスに沿って線を引きます。地図の道やグラフのように、途中で方向が変わっても線を途切れさせたくないときに使います。

## Playground

`lineWidth` を 32 にし、`cap` を Butt → Square → Round と切り替えて、白い点と線の先端を比べます。`join` で中央の山の形、`ink` で線の色を変えられます。プレビューの右側をクリックするほど線が太くなります。

<!-- lumyte:example id=strokes kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

int lineWidth = 20;
LineCap2D cap = LineCap2D.Round;
LineJoin2D join = LineJoin2D.Miter;
SRgba<float> ink = new SRgba<float>(0.17f, 0.81f, 0.74f, 1);

void Draw(Canvas2D canvas)
{
    canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
    var path = new PathBuilder2D();
    path.MoveTo(new Vector2(36, 126));
    path.LineTo(new Vector2(96, 126));
    path.LineTo(new Vector2(160, 46));
    path.LineTo(new Vector2(224, 126));
    path.LineTo(new Vector2(284, 126));
    var style = new StrokeStyle2D { Width = lineWidth, Cap = cap, Join = join };
    canvas.StrokePath(path.Build(), ink, style);
    canvas.FillCircle(new Vector2(36, 126), 2, SRgba<float>.White);
    canvas.FillCircle(new Vector2(284, 126), 2, SRgba<float>.White);
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(160, lineWidth), ink, revision),
    pointerMove: p => { lineWidth = Math.Clamp((int)MathF.Round(p.X / 8), 2, 36); revision++; },
    caption: () => $"幅 {lineWidth} ・ 端 {cap} ・ 角 {join}");
```

<!-- lumyte:verify -->
```csharp
example.MovePointer(new Vector2(256, 90));
if (example.Snapshot.Position.Y != 32 || example.Record().Count != 4) throw new InvalidOperationException("Stroke width");
```

## 引数

`StrokePath(path, color, style)` の `path` は `PathBuilder2D.Build()` で作った `Path2D` です。`color` には `SRgba<float>` を、`style` には `StrokeStyle2D` を渡します。線に色の変化を付けるなら、`color` を [PaintGraph2D](gradients.md) に置き換えます。

## 線の太さ（Width）

`Width` は 0 より大きい有限値で、既定値は 1 です。幅 32 なら中心線から両側へ 16 ずつ広がります。既定ではパスと同じ座標系で幅を測るので、図形全体を 2 倍に拡大すれば線も 2 倍に太くなります。

## 線端（Cap）

白い点が示すのは、線の端ではなくパスの始点と終点です。`Butt`（既定）は点の位置で止まり、`Square` は幅の半分だけ先まで伸びます。`Round` も同じだけ先まで届きますが、外側は半円です。

閉じた輪郭を描くときは `Close()` を使います。始点と終点もつなぎ目になるので、`Cap` ではなく `Join` が効きます。

## 曲がり角（Join）

- `Miter`（既定）：両側の線を延ばし、交点まで角をとがらせます。
- `Bevel`：角の先を直線で切り落とします。
- `Round`：外側を円弧でつなぎます。

`Miter` で角度が鋭いと、先端が遠くまで伸びます。中心線の頂点から先端までの距離が半幅の `MiterLimit` 倍を超えると、`Bevel` に切り替わります。既定値は 4 で、1 以上を指定します。

## チャレンジ：角に隙間ができる

`DrawLine` を 4 回呼んでも `Join` が効きません。何を変えますか。

<!-- docs:hint -->

前の線と次の線が隣同士だと描画側が判断できるのはどんな形でしょうか。

<!-- docs:answer -->

`MoveTo` で始点を置き、続く頂点を `LineTo` で追加して一度だけ `StrokePath` します。独立した線には両端があるだけで接合部がありません。

<!-- docs:end -->

次へ：[1 本の線分を引く](line.md) ／ [曲線の制御点](curves.md) ／ [地図を動かす](../../maps/browser.md)
