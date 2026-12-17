# 三角形をつないで塗る（DrawMesh）

`DrawMesh` は、頂点と三角形の組み合わせが分かっている図形を塗ります。ここでは 2 枚の三角形でたこを作り、片方の角に向かって色を薄くします。

## Playground

`tipX` で上の頂点を左右に動かし、`tipCoverage` で薄い角にどれだけ色を残すかを変えます。`fadeLeft` を切り替えるか、プレビューをクリックすると、薄くする角が左右で入れ替わります。

<!-- lumyte:example id=mesh kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

int tipX = 160;
float tipCoverage = 0.15f;
bool fadeLeft = false;

void Draw(Canvas2D canvas)
{
    canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
    MeshVertex2D[] vertices = [
        new(new Vector2(tipX, 20), 1),
        new(new Vector2(286, 78), fadeLeft ? 1 : tipCoverage),
        new(new Vector2(160, 160), 1),
        new(new Vector2(34, 78), fadeLeft ? tipCoverage : 1)
    ];
    uint[] indices = [0, 1, 2, 0, 2, 3];
    var mesh = new Mesh2D(vertices, indices);
    canvas.DrawMesh(mesh, PaintGraph2D.Solid(SRgba<float>.SkyBlue));
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(fadeLeft ? 34 : 286, 78), SRgba<float>.SkyBlue, revision),
    click: () => { fadeLeft = !fadeLeft; revision++; },
    caption: () => $"{(fadeLeft ? "左" : "右")}の角の被覆率 {tipCoverage:P0}");
```

<!-- lumyte:verify -->
```csharp
if (example.Snapshot.Position.X != 286 || example.Record().Count != 2) throw new InvalidOperationException("Right tip");
example.Click();
if (example.Snapshot.Position.X != 34 || example.Record().Count != 2) throw new InvalidOperationException("Left tip");
```

## 頂点と三角形を指定する

- `vertices`：`MeshVertex2D` に位置と被覆率を渡します。番号は 0 から始まり、例では上、右、下、左の順です。
- `indices`：3 個の番号で 1 枚の三角形を指定します。`0, 1, 2` が右側、`0, 2, 3` が左側です。上と下を結ぶ辺を共有するので、頂点 0 を動かすと両方の三角形が変形します。
- `paint`：メッシュ全体に使う塗りです。頂点に色や画像の座標を持たせるのではなく、`DrawMesh` の第 2 引数で指定します。

## 角だけを薄くする

被覆率は塗りをどれだけ通すかを表す 0〜1 の値です。三角形の内側では 3 頂点の値を位置に応じて補間します。`tipCoverage` を 0 にしても半分すべては消えません。角から共有辺へ近づくにつれて濃くなります。1 にすると左右とも同じ濃さです。

## 重なる部分と輪郭

同じメッシュ内で三角形が重なると、標準の描画では被覆率の最大値を使います。半透明の紙を重ねたように濃くしたいときは、別々の `DrawMesh` で描きます。輪郭をなめらかにしたいときは、外周に被覆率の低い頂点を加えます。

`Mesh2D` は作成時に両配列をコピーします。元の配列だけを変更しても、作成済みのメッシュは変わりません。番号の個数は 3 の倍数にし、必ず配列内の頂点を指すようにします。

[塗りをグラデーションにする](gradients.md) ／ [輪郭から形を作る](paths.md) ／ [同じ絵を何度も使う](content.md)
