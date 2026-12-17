# パスの塗り規則と穴の開け方（FillPath）

`FillPath` は直線や曲線で囲んだ領域を塗ります。窓のあるアイコンのように、内側に背景を見せたいときは外枠と内枠を同じパスに入れます。

## Playground

`rule` を EvenOdd から NonZero に変えると中央の穴が埋まります。そのまま `reverse` をオンにするかプレビューをクリックして、内枠の向きだけを反転してみましょう。`holeSize` で内枠の大きさを調整できます。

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

## 引数

`FillPath(path, color, rule)` の `path` は `Path2D`、`color` は `SRgba<float>` です。`color` の代わりに [PaintGraph2D](gradients.md) も指定できます。`rule` はどこを内側とみなすかを決める `FillRule2D` です。**省略したときは NonZero** で、見本の初期値は比較のため `EvenOdd` にしています。

## 輪郭を閉じる（Close）

`MoveTo` で角を一つ決め、`LineTo` で残りの角をたどります。`Close()` は最後の点と始点をつなぎ、現在の点を始点に戻します。次の `MoveTo` からは別の輪郭です。

見本の `Ring` は中心から各辺までの距離を受け取ります。`holeSize` が 32 なら内枠の一辺は 64 です。外枠と内枠を別々に `FillPath` すると、後の塗りが重なるだけで穴は開きません。

## 内側を決める（EvenOdd・NonZero）

中心から右に半直線を引くと、内枠と外枠を 1 回ずつ横切ります。

- `EvenOdd` は横切った回数が奇数なら塗ります。中心では 2 回なので、輪郭の向きに関係なく穴が開きます。
- `NonZero` は横切る向きに応じて 1 を足し引きし、合計が 0 でなければ塗ります。二つの輪郭が同じ向きなら中心も塗り、逆向きなら打ち消し合って穴が開きます。

`reverse` を切り替えても見た目が変わらないときは、まず `EvenOdd` を選んでいないか確認してください。

## 輪郭のぎざぎざを抑える（SetPathAntialias）

`canvas.SetPathAntialias(true)` が既定の状態です。以降の `FillPath` で、境界の画素が図形にどれだけ覆われるかを調べて縁をなめらかにします。`false` にすると物理画素の中心だけで内外を決めます。違いは、見本のような整数座標の正方形よりも斜線や曲線でよく分かります。

これはペイントのフィルターやクリップの境界を切り替える設定ではありません。一部の図形にだけ使うときは、設定前に `Save()` し、塗った後に `Restore()` します。

次へ：[塗りをグラデーションにする](gradients.md) ／ [パスを使って切り抜く](clip-path.md)
