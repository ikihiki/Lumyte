# 2 本指のピンチと回転を読み取る

2 本目が触れた時点からの距離と角度の変化を、右スティックの 2 軸で受け取ります。

## Playground

2 本の指を格子の中で開くか回転させます。指を使えない場合は「40 px 広げる」「90 度回す」「離す」を順に押します。

<!-- lumyte:example id=gestures kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Processing;

var pad = preview.Input;
var origin = new InputDeviceId(3);
var generator = new TouchControllerGenerator(radius: 80, swipeDistance: 80);
generator.Generate(origin, [new FocusData(true)], pad.Now);
Vector2 gesture = Vector2.Zero;
void Clear() => gesture = Vector2.Zero;
void Read(InputData data)
{
    if (data is ControllerStickData { Stick: ControllerStick.Right } right) gesture = right.Value;
}
pad.Listen("Touch", (batch, now) =>
{
    foreach (var record in batch.Span)
    {
        if (record.DeviceId != origin) continue;
        foreach (var data in generator.Generate(origin, [record.Data], now)) Read(data);
        if (record.Data is FocusData { IsFocused: false })
        {
            generator.Generate(origin, [new FocusData(true)], now);
            Clear();
        }
    }
});
void Begin()
{
    pad.Send("Touch.Began", 120, 60, contact: 101);
    pad.Send("Touch.Began", 160, 60, contact: 102);
}
preview.Button("40 px 広げる", () => { Begin(); pad.Send("Touch.Moved", 200, 60, contact: 102); });
preview.Button("90 度回す", () => { Begin(); pad.Send("Touch.Moved", 120, 100, contact: 102); });
preview.Button("離す", () =>
{
    pad.Send("Touch.Canceled", contact: 101);
    pad.Send("Touch.Canceled", contact: 102);
});
preview.Text("距離の変化", () => gesture.X.ToString("F2"));
preview.Text("回転 / π", () => gesture.Y.ToString("F2"));
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("40 px 広げる");
if (gesture.X != 0.5f) throw new InvalidOperationException("Pinch");
preview.Invoke("90 度回す");
if (Math.Abs(gesture.Y - 0.5f) > 0.001f || gesture.X != 0) throw new InvalidOperationException("Rotation");
preview.Invoke("離す");
if (gesture != Vector2.Zero) throw new InvalidOperationException("End gesture");
```

## 拡大率と距離差は違う

右スティックの X は距離差を半径 80 で割り、−1〜1 に収めた値です。倍率そのものではありません。Y は初期の角度からの差を半周以内に折り返し、π で割った値です。接触数が 2 でなくなると右スティックはゼロになります。

固定例では毎回 2 点を置き直します。実際の指と固定例を混ぜず、切り替える前に「離す」を押してください。

## チャレンジ：距離だけを変えて回転をゼロに保つ

<!-- docs:hint -->

2 点を結ぶ線の向きに注目します。

<!-- docs:answer -->

「40 px 広げる」のように同じ直線上で離せば、X は 0.5 で Y は 0 です。

<!-- docs:end -->

次へ：[キー変更](rebind.md) ／ [入力の目次](README.md)
