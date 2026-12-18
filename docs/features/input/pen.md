# ペン：筆圧と線の太さ

筆圧をそのまま太さにする場合と、弱い筆圧を細かく描き分ける場合を比べます。

## Playground

ペンで格子をなぞると黄色い線の太さが変わります。ペンがなければ「筆圧 50%」を押し、指数を 1 と 2 で比べます。指やマウスのドラッグでは横位置を仮の筆圧にします。

<!-- lumyte:example id=pen kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Processing;

var pad = preview.Input;
int exponent = 2;
float raw = 0, force = 0;
void Read(PenData pen)
{
    raw = pen.Pressure ?? 0;
    var correction = new AnalogCorrection(Vector2.Zero, pressureExponent: exponent);
    force = ((PenData)correction.Process([pen], pad.Now)[0]).Pressure ?? 0;
}
pad.Listen("Pen", (batch, _) =>
{
    foreach (var record in batch.Span)
        if (record.Data is PenData { IsInContact: true } pen) Read(pen);
});
pad.Slider(nameof(exponent), "筆圧の指数", exponent, 1, 4, 1, n => exponent = n);
preview.Button("筆圧 50%", () => pad.Send("Pen.Down", 160, 80, pressure: 0.5));
preview.Text("入力", () => raw.ToString("F2"));
preview.Text("補正後", () => force.ToString("F2"));
preview.Text("太さ (px)", () => (1 + 8 * force).ToString("F1"));
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("筆圧 50%");
if (force != 0.25f) throw new InvalidOperationException("Pressure");
pad.Send("Setting", 1);
preview.Invoke("筆圧 50%");
if (force != 0.5f) throw new InvalidOperationException("Linear");
```

## 筆圧が取れない場合

`Pressure` は省略可能です。この例では未取得なら 0 として最小幅を残します。`AnalogCorrection` は筆圧を 0〜1 に収めてから指数を適用します。指数の変更後はもう一度入力してください。最後に接触した値を残して比較できます。

## チャレンジ：同じ力で何 px になる？

<!-- docs:hint -->

`0.5` を 2 乗し、最小幅 1 に加算します。

<!-- docs:answer -->

指数 2 なら 3 px、指数 1 なら 5 px です。太さの範囲は変えずに中間の応答が変わります。

<!-- docs:end -->

次へ：[ゲームパッド](gamepad.md) ／ [入力の目次](README.md)
