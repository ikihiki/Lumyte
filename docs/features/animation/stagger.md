# 開始時刻をずらす（AnimationTimelineBuilder）

2 本のゲージを少しずらして伸ばします。リストの行を順番に出したいときのように、開始時刻を計算で決めるケースに向いています。

## 動きを比べる

スライダーを 0.75 秒に合わせて切り替えると、右は左の 3 分の 1 の高さになります。1.5 秒を過ぎると両方とも同じ高さになります。

<!-- lumyte:example id=stagger kind=drawing2d -->
```csharp
using System.Numerics;
using Lumyte.Animation;
using Lumyte.Core.Time;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using static Lumyte.Animation.ComposeAnimation;

var duration = Duration.FromSeconds(2);
var left = AnimationChannel<float>.Create();
var right = AnimationChannel<float>.Create();
var grow = new Tween<float>(0, 120, Duration.FromSeconds(1),
    AnimationInterpolators.Float, AnimationEasing.Linear);
var second = Timeline()[Track<float>(right, grow)].Build();
var sync = Meters(0);
var offset = Meters(0.5);
var output = new AnimationOutput();

AnimationPlayback Meters(double delay)
{
    var builder = new AnimationTimelineBuilder();
    builder.Add(Duration.Zero, grow, left);
    builder.AddTimeline(Duration.FromSeconds(delay), second);
    builder.SetDuration(duration);
    var player = new AnimationPlayback(new ManualClock(), builder.Build());
    player.Play();
    player.Pause();
    return player;
}

Vector2 Sample(Duration time, bool stagger)
{
    var player = stagger ? offset : sync;
    player.Seek(time);
    output.Clear();
    player.Update(output, []);
    output.TryGet(left, out float a);
    output.TryGet(right, out float b);
    return new(a, b);
}

void Draw(Canvas2D canvas, Vector2 value)
{
    void Meter(int x, float height, SRgba<float> color)
    {
        canvas.FillRoundedRect(new Rect2D(x, 24, 68, 132), 8, SRgba<float>.White);
        if (height > 0)
            canvas.FillRect(new Rect2D(x + 6, 150 - height, 56, height), color);
    }
    Meter(72, value.X, SRgba<float>.SkyBlue);
    Meter(180, value.Y, SRgba<float>.Orange);
    for (int y = 30; y <= 150; y += 30)
        canvas.FillRect(new Rect2D(153, y, 14, 2), SRgba<float>.White);
}

return MotionPreview.Create(duration, 0, "2 本目を 0.5 秒遅らせる", Sample, Draw,
    value => $"左 {value.X:F0} ・ 右 {value.Y:F0}");
```

<!-- lumyte:verify -->
```csharp
var controls = example.Timeline ?? throw new InvalidOperationException("Missing transport.");
controls.Seek(0.75);
var before = example.Snapshot.Position;
controls.SetOption!(true);
var after = example.Snapshot.Position;
if (before != new Vector2(90, 90) || after != new Vector2(90, 30))
    throw new InvalidOperationException("Unexpected stagger comparison.");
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

## 開始時刻は全体の先頭から数える

`Add(start, source, channel)` は値のソースを、`AddTimeline(start, timeline)` は組み立て済みのまとまりを配置します。ここでは左に `grow` を直接、右には同じ `grow` を別チャンネルに流す短いタイムラインを配置しています。

`start` は直前の要素が終わってからの待ち時間ではありません。右の開始を 0.5 秒にすれば、再生 0.75 秒の時点で右が進んだのは 0.25 秒です。項目が増えても `行番号 × ずらす秒数` で先頭からの位置を決められます。

## 余白で終わりを見せる

`SetDuration` で終了を 2 秒に固定し、両方が伸びたところを見せます。最後の要素の終点より短い長さを指定するのではなく、末尾に余白が必要なときに使います。`Build()` は時刻ごとではなく、配置を決めた段階で呼びます。

関連：[直列と並列](sequence.md) ／ [チャンネルを分ける理由](channels.md)
