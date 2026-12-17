# パスと曲線：制御点で軌道を決める

左右の点の間でコインが跳ねる軌道を作ります。オレンジは曲線を引っ張る制御点で、通過点ではありません。

## Playground

`controlX` と `controlY` を動かすか、プレビューをクリックして制御点を置きます。`guides` を外すと軌道だけになります。

## コードと操作例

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

## 頂点を狙った高さに置く

制御点の X を 160 に固定すると、左右対称の 2 次ベジェ曲線になります。中間の Y は `(136 + controlY) / 2` です。初期値の 14 なら Y は 75 で、制御点までは届きません。上下が逆に見えたら画面では下が正の Y であることを思い出してください。

始点と終点で向きを別々に指定するなら `CubicTo(最初の制御点, 次の制御点, 終点)` を使います。軌道を決めるのがパス、その上をいつどこまで進むかを決めるのが[アニメーション](../../animation/player.md)です。

次へ：[閉じた輪郭の塗り規則](paths.md)
