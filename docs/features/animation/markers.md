# 通過した時刻で合図を受け取る（Marker）

歩行の 0.25 秒に左足、0.75 秒に右足が着きます。フレームが遅れて一度に 1 秒進んでも両方の合図を受け取る例です。ここでは音は鳴らさず、音を鳴らすタイミングを表示します。

## 1 ステップずつ試す

「1 秒進める」で左右の合図をまとめて拾い、もう一度押して周回番号を比べます。「リセット」してから「0.5 秒へシーク」→「0.5 秒進める」では右足だけになります。

<!-- lumyte:example id=markers kind=signals -->
```csharp
using Lumyte.Animation;
using Lumyte.Core.Time;
using static Lumyte.Animation.ComposeAnimation;

var clock = new ManualClock();
var quarter = Duration.FromSeconds(0.25);
var half = Duration.FromSeconds(0.5);
var clip = Timeline()[Sequence()[
    Delay(quarter), Marker("足音", "左"),
    Delay(half), Marker("足音", "右"), Delay(quarter)]].Build();
var player = new AnimationPlayback(clock, clip, AnimationWrapMode.Loop);
var events = new List<AnimationEventOccurrence>();
var output = new AnimationOutput();
player.Play();

void Read()
{
    events.Clear();
    output.Clear();
    player.Update(output, events);
}

preview.Text("位置", () => player.Position.TotalSeconds);
preview.Text("今回の合図", () => events.Count == 0 ? "なし" :
    string.Join("、", events.Select(e => $"{e.LoopIndex}:{e.Event.Payload}")));
preview.Text("最初の合図まで", () => events.Count == 0 ? "―" : $"{events[0].UpdateOffset.TotalSeconds:F2} 秒");
preview.Button("1 秒進める", () => { clock.Advance(Duration.FromSeconds(1)); Read(); });
preview.Button("0.5 秒へシーク", () => { player.Seek(half); Read(); });
preview.Button("0.5 秒進める", () => { clock.Advance(half); Read(); });
```

<!-- lumyte:verify -->
```csharp
preview.Invoke("1 秒進める");
if (events.Count != 2 || events[0].Event.Payload != "左" || events[1].Event.Payload != "右"
    || events[0].UpdateOffset != quarter)
    throw new InvalidOperationException("Expected two footsteps.");
preview.Invoke("1 秒進める");
if (events[0].LoopIndex != 1)
    throw new InvalidOperationException("Expected another loop.");
preview.Invoke("0.5 秒へシーク");
if (events.Count != 0)
    throw new InvalidOperationException("Seek must not replay markers.");
preview.Invoke("0.5 秒進める");
if (events.Count != 1 || events[0].Event.Payload != "右")
    throw new InvalidOperationException("Expected only the right foot.");
```

## 現在位置だけでは分からないこと

`Position == 0.25 秒` のように判定すると、0.2 秒から 0.3 秒に飛んだ更新で足音が消えます。`Marker` は長さを持たない合図です。`Sequence` 内の待ち時間の合計で置き場所が決まります。時刻が分かっていれば [ビルダー](stagger.md) の `AddEvent(time, name, payload)` で指定しても構いません。

`Update` は通過した合図を渡されたリストへ追加します。前回の分を処理したら空にして、今回の分だけを読みます。

- `Event.Name` は種類（足音）、`Event.Payload` は補足情報（左右）です。
- `LoopIndex` は外側のループ番号で、最初が 0 です。位置が 0 に戻ってもどの周回の足音か区別できます。
- `UpdateOffset` は更新区間の中での発生位置です。0.5 秒から進めて右足に着くまでの時間は、等速なら 0.75 秒ではなく 0.25 秒です。

## シークは移動先の確認

`Seek` は再生位置を移し、飛ばした区間の合図を発生させません。この例のようにループの途中へシークすると周回番号もそこから数え直します。編集用プレビューと、ゲーム内で時間を進める処理を使い分けます。

## チャレンジ：遅いフレームで足音を落とさない

1 回の更新で 2.5 秒進めたら何件届くでしょうか。

<!-- docs:hint -->

1 秒で両足 1 回ずつ、最後の半秒は左だけです。

<!-- docs:answer -->

5 件です。`0:左、0:右、1:左、1:右、2:左` です。最初の 1 件だけでなくリスト全体を処理します。

<!-- docs:end -->

関連：[ループの境界](loop.md) ／ [状態遷移をまたぐ合図](state-events.md)
