# 矩形でクリッピングする（ClipRect）

`ClipRect` はこれから描く図形のうち、指定した矩形の内側だけを見せます。ミニマップの枠を固定したまま、奥の景色だけをスクロールさせるときに使います。

## Playground

`clipWidth` で窓の幅を、`offsetX` またはプレビューのクリックでオレンジの円の位置を変えます。`diamond` をオンにすると、同じ幅のひし形の窓と見比べられます。

<!-- lumyte:example id=clip kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

int clipWidth = 160;
int offsetX = 0;
bool diamond = false;

void Draw(Canvas2D canvas)
{
    canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
    canvas.Save();
    float half = clipWidth / 2f;
    if (diamond)
    {
        var window = new PathBuilder2D();
        window.MoveTo(new Vector2(160, 20));
        window.LineTo(new Vector2(160 + half, 90));
        window.LineTo(new Vector2(160, 160));
        window.LineTo(new Vector2(160 - half, 90));
        window.Close();
        canvas.ClipPath(window.Build());
    }
    else
    {
        canvas.ClipRect(new Rect2D(160 - half, 20, clipWidth, 140));
    }

    canvas.FillRect(new Rect2D(0, 0, 320, 180), SRgba<float>.SkyBlue);
    canvas.Translate(new Vector2(offsetX, 0));
    canvas.FillCircle(new Vector2(160, 90), 48, SRgba<float>.Orange);
    canvas.Restore();
    canvas.FillRect(new Rect2D(36, 168, 248, 2), SRgba<float>.White);
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(160 + offsetX, 90), SRgba<float>.Orange, revision),
    pointerMove: p => { offsetX = Math.Clamp((int)p.X - 160, -100, 100); revision++; },
    caption: () => $"窓の幅 {clipWidth} ・ 移動 {offsetX}");
```

<!-- lumyte:verify -->
```csharp
example.MovePointer(new Vector2(280, 100));
if (example.Snapshot.Position.X != 260 || example.Record().Count != 4) throw new InvalidOperationException("Clip and translate");
```

## 窓の位置と大きさ（ClipRect）

`ClipRect(rect)` の引数は `Rect2D(X, Y, Width, Height)` です。左上の位置と、0 以上の幅・高さを指定します。初期値では X = 80〜240、Y = 20〜160 の窓になります。

[FillRect](rect.md) と違って、窓を設定しただけでは何も描きません。紺色の背景はそのまま残り、後から塗った水色が窓の形に見えます。

## 窓と中身を別々に動かす

`ClipRect` は呼んだ時点の変換で窓を固定します。見本ではその後に `Translate` するので、窓は中央に残り、円だけが動きます。窓ごと動かすときは、先に `Translate` してから切り抜きます。

クリップを続けて指定すると、置き換えではなく共通部分だけが残ります。窓の外にも描くには、切り抜く前に `Save()` し、後で `Restore()` します。一番下の白い線が見えるのは、描画範囲を戻してから線を描いたためです。

## 窓をひし形にする（ClipPath）

`diamond` がオンのときは、矩形の各辺の中点を結んだパスを `ClipPath` に渡しています。幅と高さが同じでも四隅が見えなくなります。窓を二つ並べる場合は [ClipPath と ClipPathUnion](clip-path.md) を使い分けます。

## 隣り合うタイルの境界を決める（ClipOwnershipRect）

通常の窓には縁をなめらかにする `ClipRect` を使います。地図のタイルのように、境界上の画素を必ず片方だけが描くようにしたい場合は `ClipOwnershipRect(rect)` を使います。

こちらは変換後の領域に物理画素の中心が入るかで、画素単位に分けます。範囲は最小側を含み、最大側を含まない `[minimum, maximum)` です。たとえば変換なしで X = 5.5 を境界にすると、中心がちょうど X = 5.5 の画素は右側が担当します。

隣同士で境界を正確に共有するには、左上と右下を `Vector2` で渡す `ClipOwnershipRect(minimum, maximum)` が使えます。幅から右端を計算し直さずに、左タイルの右端と右タイルの左端に同じ値を指定できます。

次へ：[パスで切り抜く](clip-path.md) ／ [前景と背景を合成する](layers.md) ／ [地図をパンする](../../maps/browser.md)
