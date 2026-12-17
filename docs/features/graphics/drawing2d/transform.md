# 座標変換で図形を動かす（Translate・Rotate・Scale）

矢印の軸と先端を別々に描いても、座標系を変えればまとめて移動・回転・拡縮できます。矢印は原点の近くで作り、その原点を画面中央の白い点に合わせます。

## Playground

`degrees` で角度、`zoom` で拡大率、`mirror` で左右の反転を変更します。反転をオフにしてプレビューをクリックすると、矢印がその方向を向きます。右向きが 0 度です。

<!-- lumyte:example id=transform kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

int degrees = -25;
float zoom = 1;
bool mirror = false;

void Draw(Canvas2D canvas)
{
    canvas.FillRect(new Rect2D(0, 0, 320, 180), new SRgba<float>(0.05f, 0.12f, 0.2f, 1));
    canvas.Save();
    canvas.Translate(new Vector2(160, 90));
    canvas.Rotate(degrees * MathF.PI / 180);
    canvas.Scale(new Vector2(mirror ? -zoom : zoom, zoom));
    canvas.FillRoundedRect(new Rect2D(-42, -12, 65, 24), 6, SRgba<float>.SkyBlue);
    var head = new PathBuilder2D();
    head.MoveTo(new Vector2(14, -30));
    head.LineTo(new Vector2(54, 0));
    head.LineTo(new Vector2(14, 30));
    head.Close();
    canvas.FillPath(head.Build(), SRgba<float>.Orange);
    canvas.Restore();
    canvas.FillCircle(new Vector2(160, 90), 4, SRgba<float>.White);
}

int revision = 0;
return new DrawingExample2D(
    record: Draw,
    snapshot: () => new DrawingExampleState(new Vector2(degrees, zoom), SRgba<float>.Orange, revision),
    pointerMove: p =>
    {
        degrees = (int)MathF.Round(MathF.Atan2(p.Y - 90, p.X - 160) * 180 / MathF.PI);
        revision++;
    },
    caption: () => $"角度 {degrees}° ・ {zoom} 倍");
```

<!-- lumyte:verify -->
```csharp
example.MovePointer(new Vector2(160, 162));
if (example.Snapshot.Position.X != 90 || example.Record().Count != 4) throw new InvalidOperationException("Down direction");
```

## 描画状態を保存する（Save）

`canvas.Save()` は現在の変換、クリップ、[パスのアンチエイリアス設定](paths.md)などを保存します。画面の画像をコピーする命令ではありません。矢印だけに変換を掛けるため、背景を描いた後で保存します。

## 原点を移す（Translate）

`Translate(offset)` の `offset` は X、Y の移動量を組にした `Vector2` です。見本では (160, 90) だけ移動するので、矢印のローカル座標 (0, 0) が画面中央に対応します。位置を絶対座標で指定する命令ではなく、続けて呼ぶと移動量が加わります。

## 原点の周りを回す（Rotate）

`Rotate(radians)` は角度をラジアンで受け取ります。度から変換するには `degrees * MathF.PI / 180` を使います。Y が下向きの画面では、正の角度は時計回りです。回転の中心を変えたいときは、先に `Translate` で原点を移します。

## 拡大・縮小・反転する（Scale）

`Scale(scale)` には X と Y の倍率を `Vector2` で渡します。両方を 1.5 にすると縦横ともに 1.5 倍、X だけを負にするとローカル座標で左右が反転します。0 も指定できますが、その軸方向の長さはなくなります。

## 行列を組み合わせる（ConcatTransform）

`ConcatTransform(transform)` は `Matrix3x2` を受け取り、現在の変換を `transform * 現在の行列` に更新します。`Translate`、`Rotate`、`Scale` も、それぞれ移動・回転・拡縮の行列を作ってこの命令を呼びます。

見本での呼び出し順は `Translate` → `Rotate` → `Scale` ですが、矢印の点には **拡縮 → 回転 → 移動** の順で作用します。先に回転してから移動を指定すると、移動の方向まで回ってしまいます。

## 描画状態を戻す（Restore）

`canvas.Restore()` は直近の `Save()` の状態に戻します。矢印はそのまま残り、次の白い点は矢印の変換を受けません。保存を入れ子にしたときは内側から戻します。対応する `Save` がない `Restore` や、戻し忘れたままの `End()` はエラーです。

## チャレンジ：先端の位置

`mirror` をオフ、倍率を 1、角度を 90 度にすると、ローカル座標 (54, 0) の先端はどこに来るでしょうか。

<!-- docs:hint -->

まず (54, 0) を原点のまわりで時計回りに回し、最後に中心の座標を足します。

<!-- docs:answer -->

(0, 54) に (160, 90) を足して (160, 144) です。反転をオンにすると逆側の (160, 36) に来ます。

<!-- docs:end -->

次へ：[動く図形を固定した窓で切り抜く](clip.md) ／ [入力から移動まで](../../game/movement.md)
