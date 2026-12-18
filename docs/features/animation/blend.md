# 2 本の動きを混ぜる（Blend）

歩く位置から走る位置へ、別々に作った動きを連続的に切り替えます。ここでは平行な 2 本の経路を使い、どちらの動きがどれだけ効くかを見えるようにします。

## 動きを比べる

白い点は混ぜる前の位置、オレンジは結果です。スライダーを 1 秒に合わせて切り替えると、X は同じまま Y だけが変わります。「先頭」と終端ではスイッチを切り替えても差がないことを確かめましょう。

<!-- lumyte:example id=blend kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

var duration = Duration.FromSeconds(2);
Tween<Vector2> Lane(float y) => new(new Vector2(36, y), new Vector2(284, y),
    duration, AnimationInterpolators.Vector2, AnimationEasing.Linear);
var upper = Lane(38);
var lower = Lane(142);

AnimationBlend<Vector2> Mix(AnimationEasing easing) => new(upper, lower,
    new Tween<float>(0, 1, duration, AnimationInterpolators.Float, easing),
    AnimationInterpolators.Vector2);

var linear = Mix(AnimationEasing.Linear);
var late = Mix(AnimationEasing.EaseIn);
Vector2 Sample(Duration time, bool slow) => (slow ? late : linear).Sample(time);

void Draw(Canvas2D canvas, Vector2 value)
{
    canvas.FillRect(new Rect2D(value.X - 1, 38, 2, 104), SRgba<float>.White);
    foreach (int y in new[] { 38, 142 })
    {
        canvas.FillRect(new Rect2D(36, y - 2, 248, 4), SRgba<float>.SkyBlue);
        canvas.FillCircle(new Vector2(value.X, y), 7, SRgba<float>.White);
    }
    canvas.FillCircle(value, 14, SRgba<float>.Orange);
    canvas.FillCircle(new Vector2(value.X - 4, value.Y - 4), 4, SRgba<float>.White);
}

return MotionPreview.Create(duration, 0, "下の経路へゆっくり寄せる", Sample, Draw,
    value => $"下の重み {(value.Y - 38) / 104:P0} ・ Y = {value.Y:F0}");
```

<!-- lumyte:verify -->
```csharp
var controls = example.Timeline ?? throw new InvalidOperationException("Missing transport.");
controls.Seek(1);
var before = example.Snapshot.Position;
controls.SetOption!(true);
var after = example.Snapshot.Position;
if (before != new Vector2(160, 90) || after != new Vector2(160, 64))
    throw new InvalidOperationException("Unexpected blend comparison.");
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

## 位置のカーブと、混ぜ方のカーブ

`AnimationBlend<Vector2>` は時刻に応じた重みを使い、`upper` と `lower` の同じ時刻の位置を、最後に指定した補間器で混ぜます。重みが 0 または 1 なら選ばれた側だけを読みます。各入力の長さをそろえます。長さが違う素材は先に [TimeRemap](remap.md) で時刻を合わせます。

- 重み 0：上の位置そのまま（Y = 38）。
- 重み 0.5：上と下の中間（Y = 90）。
- 重み 1：下の位置そのまま（Y = 142）。

`EaseIn` では進捗 0.5 のとき重みは 0.25 です。上から距離 104 の 4 分の 1 だけ下がるので、Y は 64 になります。

## どこで混ぜるか

重みは 0〜1 に収まるようにします。`Blend` は **値の補間** で、描いた 2 枚の画像の色を合成する処理ではありません。同じチャンネルに 2 回書く代わりに、先に 1 つの値を作ってから出力します。

関連：[時間の進みを決める](timing.md) ／ [出力チャンネル](channels.md)
