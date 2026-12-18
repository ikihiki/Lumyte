# スティック補正：デッドゾーンを調整する

スティックから手を離しても値がわずかに残る場合、中心付近をゼロにします。切り捨てた外側の範囲も端まで使えるよう補正します。

## Playground

「右へ 10%」と「右へ 60%」を順に押します。デッドゾーンを変えて同じ入力を比べます。格子は中央が原点で、離すと原点に戻ります。

<!-- lumyte:example id=correction kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Processing;

var pad = preview.Input;
int deadZone = 20;
Vector2 raw = Vector2.Zero, corrected = Vector2.Zero;
void Apply()
{
    var filter = new AnalogCorrection(Vector2.Zero, deadZone / 100f);
    var sample = new ControllerStickData(ControllerStick.Left, raw);
    corrected = ((ControllerStickData)filter.Process([sample], pad.Now)[0]).Value;
}
pad.Listen("Stick Gamepad", (batch, _) =>
{
    foreach (var record in batch.Span)
    {
        if (record.Data is ControllerStickData stick) raw = stick.Value;
        if (record.Data is FocusData { IsFocused: false }) raw = Vector2.Zero;
    }
    Apply();
});
pad.Slider(nameof(deadZone), "デッドゾーン (%)", deadZone, 0, 90, 5, n => deadZone = n);
preview.Button("右へ 10%", () => pad.Send("Stick", 0.1));
preview.Button("右へ 60%", () => pad.Send("Stick", 0.6));
preview.Text("補正前 (X, Y)", () => $"{raw.X:F2}, {raw.Y:F2}");
preview.Text("補正後 (X, Y)", () => $"{corrected.X:F2}, {corrected.Y:F2}");
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("右へ 10%");
if (corrected != Vector2.Zero) throw new InvalidOperationException("Idle noise");
preview.Invoke("右へ 60%");
if (Math.Abs(corrected.X - 0.5f) > 0.001f) throw new InvalidOperationException("Rescale");
pad.Send("Setting", 0);
if (Math.Abs(corrected.X - 0.6f) > 0.001f) throw new InvalidOperationException("No correction");
```

## 軸ごとではなく長さで判定する

`AnalogCorrection` は中心位置を引いたベクトルの長さで判定します。半径 0.2 なら長さ 0.2 以下はゼロ、0.6 は (0.6 − 0.2) ÷ (1 − 0.2) = 0.5 です。1 を超えた長さは 1 に抑えます。

実際にデバイス全体へ適用する場合は `CorrectingInputSource` を使います。操作ごとの感度とは別なので二重に補正しないようにします。

## チャレンジ：デッドゾーンを 100% にできない理由

<!-- docs:hint -->

外側に残る長さを調べます。

<!-- docs:answer -->

残りが 0 になるため、許される値は 0 以上 1 未満です。入力を無効にするには Context などで受付を切り替えます。

<!-- docs:end -->

次へ：[入力を滑らかにする](smoothing.md) ／ [入力の目次](README.md)
