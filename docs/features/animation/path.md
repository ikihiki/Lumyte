# 曲線に沿って動かす（空間ベジェ）

コインを下の列から飛び出させて右の箱に運びます。開始時刻と終了時刻を固定したまま、移動経路を直線から弧に変えます。

## 動きを比べる

白い点は両端、水色の小さな点は弧の制御点です。スライダーを 1 秒に合わせて「直線にする」を切り替え、コインの高さを比べます。前後の時刻では X も比べてみてください。

<!-- lumyte:example id=path kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

var duration = Duration.FromSeconds(2);
var start = new Vector2(32, 136);
var end = new Vector2(288, 136);
var left = new Vector2(80, 16);
var right = new Vector2(240, 16);
var arc = AnimationInterpolators.CubicBezier(left, right, AnimationInterpolators.Vector2);
Tween<Vector2> Travel(IAnimationInterpolator<Vector2> path) =>
    new(start, end, duration, path, AnimationEasing.Linear);

var curved = Travel(arc);
var direct = Travel(AnimationInterpolators.Vector2);
Vector2 Sample(Duration time, bool straight) => (straight ? direct : curved).Sample(time);

void Draw(Canvas2D canvas, Vector2 value)
{
    for (int i = 0; i <= 24; i++)
    {
        var t = Duration.FromSeconds(i / 12d);
        canvas.FillCircle(curved.Sample(t), 2, SRgba<float>.SkyBlue);
        canvas.FillCircle(direct.Sample(t), 2, SRgba<float>.White);
    }
    canvas.FillCircle(left, 5, SRgba<float>.SkyBlue);
    canvas.FillCircle(right, 5, SRgba<float>.SkyBlue);
    canvas.FillCircle(start, 6, SRgba<float>.White);
    canvas.FillCircle(end, 6, SRgba<float>.White);
    canvas.FillCircle(value, 15, SRgba<float>.Orange);
    canvas.FillRoundedRect(new Rect2D(value.X - 2, value.Y - 8, 4, 16), 2, SRgba<float>.White);
}

return MotionPreview.Create(duration, 0, "直線にする", Sample, Draw,
    value => $"X = {value.X:F1} ・ Y = {value.Y:F1}");
```

<!-- lumyte:verify -->
```csharp
var controls = example.Timeline ?? throw new InvalidOperationException("Missing transport.");
controls.Seek(1);
var before = example.Snapshot.Position;
controls.SetOption!(true);
var after = example.Snapshot.Position;
if (before != new Vector2(160, 46) || after != new Vector2(160, 136))
    throw new InvalidOperationException("Unexpected path comparison.");
controls.SetOption(false);
controls.Seek(0);
example.Click();
example.Advance(Vector2.Zero, 0.05f);
if (!example.IsPlaying || controls.Position() <= 0 || example.Record().Count == 0)
    throw new InvalidOperationException("Expected animation frames.");
controls.Seek(2);
if (example.IsPlaying || example.Record().Count == 0)
    throw new InvalidOperationException("Expected a paused final frame.");
```

## 曲がるのは時間か、経路か

`AnimationInterpolators.CubicBezier` は 2 個の**空間上の点**と、点どうしを補間する関数を受け取ります。始点と終点は `Tween<Vector2>` 側で指定します。制御点は曲線を引き寄せますが、そこを通過するとは限りません。両方の制御点が Y = 16 でも頂点は Y = 46 です。

[時間ベジェ](timing.md) は「いつどこまで進むか」を変え、こちらは「どこを通るか」を変えます。組み合わせると、同じ弧を通りながら終わりだけゆっくりにできます。`Linear` が一定にするのは曲線のパラメーターで、曲線に沿った移動距離ではありません。

## 一区間だけ曲げる

`AnimationCurve<Vector2>` を使う場合は、曲げたい区間の開始キーに `Interpolator = arc` を設定します。指定のない区間には曲線全体の補間器が使われます。軌跡の線だけを描きたいときは [PathBuilder2D](../graphics/drawing2d/curves.md) を使います。

次へ：[接線で動きを決める](hermite.md) ／ [二つの動きを混ぜる](blend.md)
