# パスで切り抜く（ClipPath・ClipPathUnion）

地図を二つの窓から見せるとき、重なった場所だけを見せるか、どちらの窓からも見せるかで命令を使い分けます。クリップは図形を描く命令ではなく、これから描く範囲を絞る命令です。

## Playground

`gap` を動かすと、ひし形の中心どうしの距離が変わります。プレビューをクリックするか `union` を切り替えて、水色とオレンジが見える範囲を比べてください。`guides` を外すと、白い輪郭を隠せます。

<!-- lumyte:example id=clip-path kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

int gap = 48;
bool union = true;
bool guides = true;

void Draw(Canvas2D canvas)
{
    Path2D Diamond(float x)
    {
        var path = new PathBuilder2D();
        path.MoveTo(new Vector2(x, 22));
        path.LineTo(new Vector2(x + 48, 90));
        path.LineTo(new Vector2(x, 158));
        path.LineTo(new Vector2(x - 48, 90));
        path.Close();
        return path.Build();
    }

    var left = Diamond(160 - gap / 2f);
    var right = Diamond(160 + gap / 2f);
    canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
    canvas.Save();
    if (union)
    {
        canvas.ClipPathUnion([(left, FillRule2D.NonZero), (right, FillRule2D.NonZero)]);
    }
    else
    {
        canvas.ClipPath(left);
        canvas.ClipPath(right);
    }

    canvas.FillRect(new Rect2D(0, 0, 320, 180), SRgba<float>.SkyBlue);
    canvas.FillCircle(new Vector2(160, 90), 30, SRgba<float>.Orange);
    canvas.Restore();
    if (guides)
    {
        var style = new StrokeStyle2D { Width = 1 };
        canvas.StrokePath(left, SRgba<float>.White, style);
        canvas.StrokePath(right, SRgba<float>.White, style);
    }
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(160 + gap / 2f, 90), SRgba<float>.Orange, revision),
    click: () => { union = !union; revision++; },
    caption: () => $"{(union ? "和集合" : "共通部分")} ・ 中心の間隔 {gap}");
```

<!-- lumyte:verify -->
```csharp
if (example.Caption?.StartsWith("和集合", StringComparison.Ordinal) != true || example.Record().Count != 5) throw new InvalidOperationException("Clip union");
example.Click();
if (example.Caption?.StartsWith("共通部分", StringComparison.Ordinal) != true || example.Record().Count != 5) throw new InvalidOperationException("Clip intersection");
```

## 共通部分だけを見せる（ClipPath）

`ClipPath(path, rule)` は、今の描画範囲と `Path2D` の内側が重なるところだけを残します。`rule` は[塗り規則](paths.md)で、既定値は `FillRule2D.NonZero` です。たとえば外枠と内枠を持つパスに `EvenOdd` を指定すると、穴を除いた部分が窓になります。

`union` をオフにすると、まず左の窓の内側に絞り、次にその中から右の窓の内側だけを残します。`gap` が 96 になると頂点が接するだけで、絵が見える面積は 0 になります。

## どちらかの内側を見せる（ClipPathUnion）

`ClipPathUnion(paths)` は `(Path2D Path, FillRule2D Rule)` の組を 1〜4096 個受け取ります。パスごとに内側を判定してからまとめるので、二つの窓が重なっても穴にはなりません。塗りは 1 回で済み、半透明の色も重なったところだけ濃くなりません。

すでに [ClipRect](clip.md) で範囲を絞っていれば、その矩形の中でだけ二つの窓が有効です。前のクリップの外まで範囲を広げる命令ではありません。

## 白い輪郭を窓の外にも描く

切り抜く前に `Save` し、空と円を描いてから `Restore` すると、元の範囲で輪郭を描けます。`guides` をオンにしたまま共通部分に切り替えると、絵が消えた場所にも白い線が残ります。

次へ：[パスの作り方](curves.md) ／ [塗りごとに切り抜いて合成する](layers.md)
