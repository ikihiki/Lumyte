# ベジェ曲線を描く（QuadraticTo・CubicTo）

`PathBuilder2D` でコインが跳ねる軌道を作り、`StrokePath` で線を引きます。両端の位置を変えずに、途中の曲がり方を制御点で調整できます。

## Playground

`controlX` と `controlY` を動かすか、プレビューをクリックしてオレンジの制御点を置きます。白い線と水色の曲線が両端でどの方向を向くか比べてから、`guides` を外して軌道だけを見てみましょう。

<!-- lumyte:example id=curves kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

int controlX = 160;
int controlY = 14;
bool guides = true;

void Draw(Canvas2D canvas)
{
    canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
    var a = new Vector2(24, 136);
    var b = new Vector2(296, 136);
    var control = new Vector2(controlX, controlY);
    var arc = new PathBuilder2D();
    arc.MoveTo(a);
    arc.QuadraticTo(control, b);
    if (guides)
    {
        var line = new StrokeStyle2D { Width = 1 };
        canvas.DrawLine(a, control, SRgba<float>.White, line);
        canvas.DrawLine(control, b, SRgba<float>.White, line);
        canvas.FillCircle(control, 6, SRgba<float>.Orange);
    }

    canvas.StrokePath(arc.Build(), SRgba<float>.SkyBlue, new StrokeStyle2D { Width = 6 });
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(controlX, controlY), SRgba<float>.SkyBlue, revision),
    pointerMove: p =>
    {
        controlX = Math.Clamp((int)MathF.Round(p.X), 24, 296);
        controlY = Math.Clamp((int)MathF.Round(p.Y), 8, 172);
        revision++;
    },
    caption: () => $"制御点 ({controlX}, {controlY})");
```

<!-- lumyte:verify -->
```csharp
example.MovePointer(new Vector2(130, 60));
if (example.Snapshot.Position != new Vector2(130, 60) || example.Record().Count != 5) throw new InvalidOperationException("Control point");
```

## 始点を置く（MoveTo）

`MoveTo(point)` で輪郭を始めます。この命令だけでは線を引きません。`LineTo(end)` で直線を追加する場合も、曲線を追加する場合も、先に始点が必要です。点の座標はどれも有限の `Vector2` で渡します。

## 制御点を一つ置く（QuadraticTo）

`QuadraticTo(control, end)` は現在の点から `end` まで 2 次ベジェ曲線を引きます。曲線は始点から `control` の方向に出発し、`control` から終点に向かう方向で到着します。制御点そのものを通るとは限りません。続けて線を引くときの始点は `end` です。

### 頂点を狙った高さに置く

制御点の X を 160 に固定すると、左右対称になります。中央の Y は `(136 + controlY) / 2` です。初期値の 14 なら Y は 75 です。頂点を Y = 90 に置くには、`controlY` を 44 にします。

画面では下が Y の正方向です。`controlY` を 136 にすると水平な直線になり、136 より大きくすると下にたわみます。

## 両端の向きを別々に決める（CubicTo）

`CubicTo(control1, control2, end)` は 3 次ベジェ曲線を追加します。出発時は始点から `control1` に向かい、到着時は `control2` から終点に向かいます。

たとえば左から右へ進む S 字の道を作るなら、始点の真上に最初の制御点を、終点の真下に二つ目を置きます。途中で曲がる向きを反転できるのが、制御点を二つ使う利点です。

## パスを描画に渡す（Build）

`Build()` はここまでの線や曲線を変更できない `Path2D` にまとめます。作っただけでは表示されません。軌道を線で見せるには [StrokePath](strokes.md)、輪郭の内側に色を付けるには [FillPath](paths.md) を使います。ビルダーを `Clear()` しても、すでに作ったパスは変わりません。

次へ：[閉じた輪郭の塗り規則](paths.md) ／ [軌道の上をいつどこまで進むか決める](../../animation/player.md)
