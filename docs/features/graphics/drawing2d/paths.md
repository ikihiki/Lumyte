# 塗り規則：輪郭の内側に穴を開ける

同じパスに外枠と内枠を入れて、中心が塗られる条件を比べます。別々の `FillPath` にすると、輪郭同士の関係は判定できません。

## Playground

`rule` を NonZero にすると中央の穴が埋まります。`reverse` で内枠の向きだけを反転してみましょう。クリックでも向きを変えられます。

## コードと操作例

<!-- lumyte:example id=paths kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

FillRule2D rule = FillRule2D.EvenOdd;
bool reverse = false;
int holeSize = 32;

void Draw(Canvas2D canvas)
{
    canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
    var path = new PathBuilder2D();
    void Ring(int size, bool backwards)
    {
        int dx = backwards ? -size : size;
        path.MoveTo(new Vector2(160 - dx, 90 - size));
        path.LineTo(new Vector2(160 + dx, 90 - size));
        path.LineTo(new Vector2(160 + dx, 90 + size));
        path.LineTo(new Vector2(160 - dx, 90 + size));
        path.Close();
    }

    Ring(68, false);
    Ring(holeSize, reverse);
    canvas.FillPath(path.Build(), SRgba<float>.Orange, rule);
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(160, 90), SRgba<float>.Orange, revision),
    click: () => { reverse = !reverse; revision++; },
    caption: () => $"{rule} ・ 内枠は{(reverse ? "逆向き" : "同じ向き")}");
```

<!-- lumyte:verify -->
```csharp
example.Click();
if (example.Caption?.Contains("逆向き", StringComparison.Ordinal) != true || example.Record().Count != 2) throw new InvalidOperationException("Winding");
```

## 同じ向きのときだけ結果が違う理由

中心から右に線を引くと内枠と外枠を 1 回ずつ横切ります。`EvenOdd` は横切った回数が奇数なら塗ります。2 回なら塗りません。`NonZero` では向きに応じて加減し、合計が 0 でなければ塗ります。2 枚が同じ向きなら中心も塗り、逆向きなら打ち消し合います。

内枠を反転したのに見た目が変わらないときは、まず規則が `EvenOdd` ではないかを調べます。

次へ：[塗りをグラデーションにする](gradients.md) ／ [パスを使って切り抜く](clip.md)
