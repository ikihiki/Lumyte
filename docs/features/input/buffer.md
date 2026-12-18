# 入力バッファ：着地直前のジャンプを一度だけ使う

着地の少し前に押したジャンプを、着地するまで短く保留します。遅すぎる入力や 2 回目の消費は受け付けません。

## Playground

「199 ms 前に押す」→「着地」の順で押します。もう一度「着地」を押してから、「200 ms 前に押す」でも試します。ここでは手の速さに左右されないよう、ボタンで教材の時計を進めます。

<!-- lumyte:example id=buffer kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

int lifetimeMs = 200;
var pad = preview.Input;
var profile = new ActionProfile([new("jump", ActionValueKind.Button)], [
    new("jump-key", "jump", "game", InputControl.ForKey(Key.J), Vector2.One)
], [new("game")], [
    new("press", "game", RecognitionKind.Press, ["jump"], TimeSpan.FromSeconds(1))
]);
var actions = pad.Connect("Manual", profile, new InputBufferOptions(TimeSpan.FromMilliseconds(lifetimeMs), 1));
pad.Slider(nameof(lifetimeMs), "保持時間 (ms)", lifetimeMs, 50, 500, 50, n =>
{
    lifetimeMs = n;
    actions.QueueBufferOptions(new InputBufferOptions(TimeSpan.FromMilliseconds(n), 1));
});
string result = "待機";
void Before(int milliseconds)
{
    pad.Tap("J");
    pad.Step(milliseconds);
    result = "判定前";
}
preview.Button("199 ms 前に押す", () => Before(199));
preview.Button("200 ms 前に押す", () => Before(200));
preview.Button("着地", () => result =
    actions.Buffer.TryConsume("game", "press", pad.Now, out _) ? "ジャンプ" : "見送り");
preview.Text("保留件数", () => actions.Buffer.Count);
preview.Text("着地時の判定", () => result);
```

<!-- lumyte:verify -->
```csharp
Before(199);
preview.Invoke("着地");
if (result != "ジャンプ") throw new InvalidOperationException("Buffered");
preview.Invoke("着地");
if (result != "見送り") throw new InvalidOperationException("Twice");
Before(200);
if (actions.Buffer.Count != 0) throw new InvalidOperationException("Expired");
```

## 認識と消費は別

`Recognized` は操作が成立したことを伝えます。`TryConsume` は該当する結果を 1 件取り出して削除します。通常の解放ではすぐ消えませんが、経過時間が `Lifetime` **以上**になると期限切れです。`MaxEntries` をここでは 1 にしているため、新しい入力がもう 1 件入ると古い入力を置き換えます。

判定時間の `Window` は操作そのものの成立条件です。成立後にいつまで使えるかは `InputBufferOptions` で別に決めます。

## チャレンジ：200 ms 前の操作を受け付ける

<!-- docs:hint -->

保持時間と同じ時刻はすでに期限切れです。

<!-- docs:answer -->

250 ms に変更し、もう一度「200 ms 前に押す」→「着地」と操作します。先の試行をさかのぼって復活させるわけではありません。

<!-- docs:end -->

次へ：[スティックの補正](correction.md) ／ [入力の目次](README.md)
