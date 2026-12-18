# 絵を一瞬で切り替える（Hold・Step）

メーターの針なら途中の値も見せたいですが、スプライトのコマ番号に 1.5 番はありません。ここではカーソルを 3 枚のカードの間で動かします。

## 動きを比べる

スライダーを 0.5 秒に合わせると、カーソルは 1 枚目と 2 枚目の中間にあります。「次のキーまで固定」をオンにし、0.99 秒から 1.00 秒に動かしてください。1.50 秒ではまた滑らかに動きます。

<!-- lumyte:example id=hold kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

var duration = Duration.FromSeconds(2);
AnimationCurve<float> Cursor(bool hold) => new(duration,
    [
        new AnimationKey<float>(Duration.Zero, 56) { Hold = hold },
        new(Duration.FromSeconds(1), 160),
        new(duration, 264),
    ], AnimationInterpolators.Float);

var smooth = Cursor(false);
var stepped = Cursor(true);
var frame = new AnimationCurve<int>(duration,
    [new(Duration.Zero, 1), new(Duration.FromSeconds(1), 2), new(duration, 3)],
    AnimationInterpolators.Step<int>());

Vector2 Sample(Duration time, bool hold) =>
    new((hold ? stepped : smooth).Sample(time), frame.Sample(time));

void Draw(Canvas2D canvas, Vector2 value)
{
    for (int i = 1; i <= 3; i++)
    {
        float x = 56 + (i - 1) * 104;
        var color = i == value.Y ? SRgba<float>.SkyBlue : new SRgba<float>(0.2f, 0.3f, 0.44f, 1);
        canvas.FillRoundedRect(new Rect2D(x - 38, 32, 76, 80), 10, color);
        for (int j = 0; j < i; j++)
            canvas.FillCircle(new Vector2(x + 18 * j - 9 * (i - 1), 72), 6, SRgba<float>.White);
    }
    canvas.FillRoundedRect(new Rect2D(value.X - 23, 128, 46, 9), 4, SRgba<float>.Orange);
}

return MotionPreview.Create(duration, 0, "次のキーまで固定", Sample, Draw,
    value => $"カーソル X = {value.X:F0} ・ コマ {value.Y:F0}");
```

<!-- lumyte:verify -->
```csharp
var controls = example.Timeline ?? throw new InvalidOperationException("Missing transport.");
controls.Seek(0.5);
var before = example.Snapshot.Position;
controls.SetOption!(true);
var after = example.Snapshot.Position;
if (before.X != 108 || after != new Vector2(56, 1))
    throw new InvalidOperationException("Unexpected hold comparison.");
controls.Seek(1);
if (example.Snapshot.Position != new Vector2(160, 2)) throw new InvalidOperationException("Exact key.");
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

## 最初の区間だけ固定する

オレンジのカーソルは `AnimationKey<float>.Hold` を使います。設定するのは終点ではなく、**その区間が始まるキー**です。値は次の時刻の直前まで 56 で、1 秒ちょうどに 160 になります。2 番目のキーには指定がないので、1〜2 秒は通常の補間に戻ります。

## すべての区間を固定する

水色のカードは `AnimationInterpolators.Step<int>()` で選びます。補間の進みが 1 未満なら前の値、それ以外は次の値です。通常の進み方なら 1 秒ごとに次の番号へ切り替わります。文字列や列挙型にも使えます。

`Hold` は区間内での値の選び方です。トラックが終わったあと、結果を残すかどうかを決める [AnimationFillMode.Hold](fill.md) とは別の指定です。

次へ：[イージングを比べる](easing.md) ／ [終了後に値を手放す](fill.md)
