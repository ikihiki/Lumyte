# 進み方を時間ベジェで決める（AnimationTimings）

タブが定位置で止まる動きと、少し行き過ぎて戻る動きを比べます。移動先は固定し、経過時間をどれだけの進みに変換するかだけを変えます。

## 動きを比べる

白い線が到着点です。スライダーを 1 秒に合わせて「行き過ぎて戻る」をオンにすると、オレンジのつまみが線を越えます。2 秒ではどちらも同じ位置に止まります。

<!-- lumyte:example id=timing kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

var duration = Duration.FromSeconds(2);
AnimationCurve<float> Progress(double y) => new(duration,
    [
        new AnimationKey<float>(Duration.Zero, 0)
        {
            Timing = AnimationTimings.CubicBezier(0.25, y, 0.75, y),
        },
        new(duration, 1),
    ], AnimationInterpolators.Float);

var gentle = Progress(0.5);
var overshoot = Progress(1.3);

Vector2 Sample(Duration time, bool bounce) =>
    new((float)(time.TotalSeconds / duration.TotalSeconds),
        (bounce ? overshoot : gentle).Sample(time));

void Draw(Canvas2D canvas, Vector2 value)
{
    for (int i = 0; i < 2; i++)
        canvas.FillRoundedRect(new Rect2D(32, 50 + 68 * i, 256, 12), 6, new SRgba<float>(0.18f, 0.29f, 0.4f, 1));
    canvas.FillRect(new Rect2D(231, 24, 2, 132), SRgba<float>.White);
    canvas.FillCircle(new Vector2(32 + 200 * value.X, 56), 11, SRgba<float>.SkyBlue);
    canvas.FillCircle(new Vector2(32 + 200 * value.Y, 124), 16, SRgba<float>.Orange);
}

return MotionPreview.Create(duration, 0, "行き過ぎて戻る", Sample, Draw,
    value => $"経過 {value.X * 100:F0}% ・ 進み {value.Y * 100:F0}%");
```

<!-- lumyte:verify -->
```csharp
var controls = example.Timeline ?? throw new InvalidOperationException("Missing transport.");
controls.Seek(1);
var before = example.Snapshot.Position;
controls.SetOption!(true);
var after = example.Snapshot.Position;
if (MathF.Abs(before.Y - 0.5f) > 0.001f || MathF.Abs(after.Y - 1.1f) > 0.001f)
    throw new InvalidOperationException("Unexpected timing comparison.");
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

## X は経過、Y は進み

上の水色は経過時間の割合です。下のオレンジはキーの `Timing` で変換した割合です。`CubicBezier(x1, y1, x2, y2)` は (0, 0) と (1, 1) の間に 2 個の制御点を置きます。

曲線上で X が現在の経過割合になる場所を探し、そこの Y を読みます。制御点で X を動かすと、同じ Y に到達する時刻が変わります。X は 0〜1、Y は有限値で、1 を超えることもできます。見本は X が左右対称なので、中間の進みは 0.125 + 0.75 × y、つまり 50% または 110% です。

## 値の型に合う動きを選ぶ

座標は少し行き過ぎても描けますが、[ブレンドの重み](blend.md)は 0〜1 が必要です。行き過ぎを許さない値なら `AnimationTimings.EaseInOut` など範囲に収まる関数を使います。`IAnimationTiming.Transform` を実装すれば独自の進み方も定義できます。

次へ：[空間ベジェで軌道を変える](path.md) ／ [再生位置を写し替える](remap.md)
