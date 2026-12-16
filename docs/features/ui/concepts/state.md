# UI：状態とイベント

ユーザーの操作に応じて画面の表示を更新します。

<!-- docs:from-component button -->

## 数値と表示を共有する

音量を表す数字とつまみを別々の変数にすると、どちらかだけ変更したときにずれます。
[音量を変える](../numeric.md#example-volume)例では一つの Signal を両方から読みます。

## 読む場所と書く場所

1. 画面を組み立てる前に `var volume = Signal.Create(65d);` を一度実行します。
2. 数値表示と Slider の `value` に `volume.Value` を使います。
3. `onChanged: next => volume.Value = next` で通知された値をそのまま保存します。

ボタンの `onClick` は操作だけを通知するので、自分で次の値を決めます。
スイッチの `onChanged` は次の値を渡すので、さらに反転しません。

## よくある間違い：更新するたびに初期値に戻る

「両方に 1 を足す」を 2 回押します。クリックで二つとも増やしているのに、上は 0、下は 2 です。

<!-- lumyte:example id=recreated-state kind=drawing2d -->
```csharp
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI;
using static Lumyte.UI.Compose;
using static Lumyte.UI.Media.Compose;

var kept = Signal.Create(0);
return UiPreview.WithText(font =>
{
    var lost = Signal.Create(0);
    return Stack(spacing: 12, with: [Padding.All(16)])[
        Text(value: $"内側で作成：{lost.Value}", height: 24, layoutProvider: font),
        Text(value: $"外側で作成：{kept.Value}", height: 24, layoutProvider: font),
        Button(width: 204, height: 40, onClick: () => { lost.Value++; kept.Value++; })[
            Button.Background()[Rectangle(fill: new SRgba<float>(0.1f, 0.36f, 0.65f, 1))],
            Text(value: "両方に 1 を足す", layoutProvider: font, with: [Align.Center()])]
    ];
});
```

<!-- lumyte:verify -->
```csharp
if (example.Record().Count == 0) throw new InvalidOperationException("Missing initial drawing.");
example.MovePointer(new(48, 108));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 1) throw new InvalidOperationException("Expected click 1: recreated-state.");
example.MovePointer(new(48, 108));
example.Click();
if (example.Record().Count == 0 || example.Snapshot.Revision != 2) throw new InvalidOperationException("Expected click 2: recreated-state.");
```

- **誤り**：画面を作る関数の中で毎回 `Signal.Create(0)` を呼ぶと、次に読むのは別の Signal です。
- **修正**：同じ画面で使い続ける `kept` は関数の外で一度だけ作ります。関数コンポーネントが自分で持つ場合は [UseSignal](lifecycle.md) を使います。

## チャレンジ：操作後に数字を 0 に戻すには？

<!-- docs:hint -->

初期化のために画面を作り直す必要はありません。

<!-- docs:answer -->

リセットボタンのイベントで `kept.Value = 0` とします。ボタンを押すまでは同じ Signal を読み続けます。

<!-- docs:end -->

## 共有するか、分けるか

- [独立と共有](sharing.md)：読み書きする Signal を切り替えて、共有する範囲を試します。
- [二つの音量](../tutorial/reuse.md)：同じ関数に別々の Signal を渡し、片方だけを変えます。
- [確認画面](../tutorial/navigation.md)：画面の切り替えより外に状態を置き、戻ったときに引き継ぎます。
- [関数コンポーネント](../functions.md)：部品内だけで保持したい値には `UseSignal` を使います。

合計のように元の値から決められる状態は、別の書き込み可能な値にせず、[導出値](../../signals/README.md)にします。
再読み込みを越えて残す場合はアプリ側の保存先が必要です。

次は[入力部品と状態をつなぐ](../controls.md)か、[配置と入力範囲](layout.md)に進みます。
