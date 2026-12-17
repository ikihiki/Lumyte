# 線の太さ・線端・接合

地図の道を太くすると、終点からどれだけ線がはみ出すでしょうか。折れ線の両端と曲がり角を別々に設定します。

## Playground

`lineWidth` を 32 にし、`cap` を Butt → Square → Round と切り替えます。次に `join` を変えて中央の山を見ます。白い点は元の端点です。クリックでも太さを変えられます。

## コードと操作例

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

## 折れ線と独立した線の違い

`Butt` は端点で止まり、`Square` は幅の半分だけ直線を伸ばします。`Round` も同じだけ先まで届きますが、外側は半円です。角は `Miter` で延長線の交点まで、`Bevel` で斜めに切り、`Round` で丸くつなぎます。鋭い角では `MiterLimit` も確認します。

## チャレンジ：角に隙間ができる

`DrawLine` を 4 回呼んでも `Join` が効きません。何を変えますか。

<!-- docs:hint -->

前の線と次の線が隣同士だと描画側が判断できるのはどんな形でしょうか。

<!-- docs:answer -->

`MoveTo` で始点を置き、続く頂点を `LineTo` で追加して一度だけ `StrokePath` します。独立した線には両端があるだけで接合部がありません。

<!-- docs:end -->

次へ：[曲線の制御点](curves.md) ／ [地図を動かす](../../maps/browser.md)
