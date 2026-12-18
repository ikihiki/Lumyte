# 入力を記録して同じ操作を再生する

動作の違いを調べるときは、キーの順だけでなく、操作間の時間もそろえます。ここでは J キーの短い記録を再生します。

## Playground

「200 ms 間隔を記録」→「再生」でダブルタップが 1 回成立します。「400 ms 間隔を記録」で置き換えて比べます。

<!-- lumyte:example id=replay kind=signals -->
```csharp
using System.Numerics;
using Lumyte.Input;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

var profile = new ActionProfile([new("jump", ActionValueKind.Button)],
    [new("j", "jump", "game", InputControl.ForKey(Key.J), Vector2.One)],
    [new("game")], [
        new("dash", "game", RecognitionKind.MultiTap, ["jump"], TimeSpan.FromMilliseconds(300))
    ]);
var tape = new List<InputRecord>();
var pad = preview.Input;
pad.Listen("J", (batch, _) =>
{
    foreach (var record in batch.Span)
        if (record.Data is KeyData && tape.Count < 16) tape.Add(record);
});
int? count = null;
void Record(int interval)
{
    tape.Clear();
    count = null;
    pad.Tap("J");
    pad.Step(interval);
    pad.Tap("J");
}
void Replay()
{
    using var player = new ActionSystem(profile);
    player.QueueContextActivation("game");
    int matches = 0;
    player.Recognized += _ => matches++;
    if (tape.Count > 0) player.Advance(tape.ToArray(), tape[^1].RecordedAt);
    count = matches;
}
preview.Button("200 ms 間隔を記録", () => Record(200));
preview.Button("400 ms 間隔を記録", () => Record(400));
preview.Button("再生", Replay);
preview.Text("記録数", () => tape.Count);
preview.Text("前回の認識回数", () => count?.ToString() ?? "未再生");
```

<!-- lumyte:verify -->
```csharp
Record(200);
Replay();
Replay();
if (count != 1 || tape.Count != 4) throw new InvalidOperationException("Replay");
Record(400);
Replay();
if (count != 0) throw new InvalidOperationException("Slow tap");
```

## 同じ番号を同じシステムに渡さない

この例では `J` だけを最大 16 件、メモリーに記録します。「リセット」後、画面の J で自分のタイミングも試せます。再生用の `ActionSystem` を毎回作るので、同じ番号列をもう一度渡せます。未来の記録を渡さないよう、最後の記録の時刻を更新時刻にします。

これは 1 バッチの認識結果を比べる最小例です。ゲーム全体の再現には空の更新、フレーム境界、同じ初期状態も必要です。[診断](diagnostics.md)の Tape とは別のものです。

## チャレンジ：同じ順でも認識に違いが出る理由

<!-- docs:hint -->

2 回の J の開始時刻を比べます。

<!-- docs:answer -->

操作間隔が 300 ms を超える記録では `MultiTap` が成立しません。

<!-- docs:end -->

次へ：[入力を診断する](diagnostics.md) ／ [入力の目次](README.md)
